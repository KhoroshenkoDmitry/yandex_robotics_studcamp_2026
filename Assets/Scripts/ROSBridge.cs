using UnityEngine;

#if ENABLE_ROS_TCP
using Unity.Robotics.ROSTCPConnector;
using RosMessageTypes.Geometry;
using RosMessageTypes.Std;
#endif

public class ROSBridge : MonoBehaviour
{
    public string topicName = "/cmd_vel";
    public float maxLinearSpeed = 0.5f;
    public float maxAngularSpeed = 1.0f;
    [Range(0.1f, 1f)] public float emaAlpha = 0.8f;
    public float watchdogSeconds = 0.5f;
    public bool logWhenNoRos = true;

#if ENABLE_ROS_TCP
    private ROSConnection ros;
#endif
    private float smoothGas;
    private float smoothSteering;
    private float lastPublishTime = -999f;
    private bool watchdogTripped;

    private void Start()
    {
#if ENABLE_ROS_TCP
        ros = ROSConnection.GetOrCreateInstance();
        ros.RegisterPublisher<TwistMsg>(topicName);
        ros.RegisterPublisher<Int32Msg>("/cmd_gripper");
        ros.RegisterPublisher<Float32Msg>("/cmd_camera_pan");
#else
        if (logWhenNoRos)
            Debug.LogWarning("[ROSBridge] ENABLE_ROS_TCP not defined — publish is simulated via logs only.");
#endif
        lastPublishTime = Time.time;
    }

    private void Update()
    {
        if (Time.time - lastPublishTime > watchdogSeconds)
        {
            if (!watchdogTripped)
            {
                Debug.LogWarning($"[ROSBridge] Watchdog: no PublishCommand for {watchdogSeconds:F2}s — emergency stop.");
                watchdogTripped = true;
            }
            ForceStop();
        }
    }

    public void PublishCommand(float gas, float steering)
    {
        lastPublishTime = Time.time;
        watchdogTripped = false;

        if (Mathf.Approximately(gas, 0f) && Mathf.Approximately(steering, 0f))
        {
            smoothGas = 0f;
            smoothSteering = 0f;
        }
        else
        {
            smoothGas = emaAlpha * gas + (1f - emaAlpha) * smoothGas;
            smoothSteering = emaAlpha * steering + (1f - emaAlpha) * smoothSteering;
        }

        float lin = smoothGas * maxLinearSpeed;
        float ang = smoothSteering * maxAngularSpeed;

#if ENABLE_ROS_TCP
        var cmd = new TwistMsg();
        cmd.linear.x = lin;
        cmd.angular.z = ang;
        ros.Publish(topicName, cmd);
#else
        if (logWhenNoRos && Time.frameCount % 50 == 0)
            Debug.Log($"[ROSBridge] /cmd_vel linear.x={lin:F3} angular.z={ang:F3}");
#endif
    }

    public void PublishGripperCmd(int cmd)
    {
#if ENABLE_ROS_TCP
        var msg = new Int32Msg { data = cmd };
        ros.Publish("/cmd_gripper", msg);
#else
        if (logWhenNoRos)
            Debug.Log($"[ROSBridge] /cmd_gripper={cmd}");
#endif
    }

    public void PublishCameraCmd(float yaw)
    {
#if ENABLE_ROS_TCP
        ros.Publish("/cmd_camera_pan", new Float32Msg(yaw));
#else
        if (logWhenNoRos && Time.frameCount % 50 == 0)
            Debug.Log($"[ROSBridge] /cmd_camera_pan={yaw:F2}");
#endif
    }

    private void ForceStop()
    {
#if ENABLE_ROS_TCP
        var cmd = new TwistMsg();
        cmd.linear.x = 0;
        cmd.angular.z = 0;
        ros.Publish(topicName, cmd);
#endif
        smoothGas = 0f;
        smoothSteering = 0f;
    }
}
