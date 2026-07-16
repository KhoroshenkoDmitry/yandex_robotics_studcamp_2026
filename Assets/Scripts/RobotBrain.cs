using System.Collections.Generic;
using Unity.MLAgents;
using Unity.MLAgents.Actuators;
using Unity.MLAgents.Sensors;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class RobotBrain : Agent
{
    [Header("Components")]
    public TrackController track;
    public VirtualSensors sensors;
    public SimulatedYoloCamera yoloCamera;
    public GripperController gripper;
    public Rigidbody rb;
    public ArenaEpisodeManager arena;
    public ROSBridge rosBridge;

    [Header("Episode")]
    public Transform startAnchor;
    public float arenaHalfExtent = 6f;
    public float fallY = -0.5f;
    public int holdTicksToWin = 50;

    [Header("Training flags")]
    public bool isTraining = true;
    public bool enableDomainRandomization = true;
    public bool enableActionLatency = true;
    public bool verboseLogs = true;

    [Header("Rewards (prefer reduce reward over hard penalties)")]
    public float successBonus = 5f;
    public float approachScale = 1.0f;
    public float nearBoostDist = 0.6f;
    public float nearBoostMul = 2f;
    public float centeringScale = 0.04f;
    public float actionJerkCost = 0.015f;
    public float reverseCost = 0.02f;
    public float ultrasonicSafe = 0.35f;
    public float fallCost = 1.5f;
    public float timeCost = 0.0003f;
    public float holdShaping = 0.02f;
    public float missRetryBackupBonus = 0.015f;
    public float missRetryReorientBonus = 0.02f;

    [Header("Battery (randomized per episode)")]
    public Vector2 batteryRange = new Vector2(0.45f, 1f);

    private Vector3 startPosition;
    private float startYaw;
    private float prevBallDist;
    private bool hasPrevDist;
    private float prevGas;
    private float prevSteer;
    private int holdTicks;
    private int burstDropoutRemaining;
    private int currentActionLatency;
    private readonly Queue<float[]> actionBuffer = new Queue<float[]>();
    private float batteryLevel = 1f;

    private bool sawBallThisEpisode;
    private bool closeAttemptedNearBall;
    private bool inMissRetry;
    private int missRetryTicks;
    private string activeScenario = "default";

    private float lastLoggedCmdMotionLatency = -1f;
    private int episodeIndex;

    public override void Initialize()
    {
        if (rb == null) rb = GetComponent<Rigidbody>();
        if (track == null) track = GetComponent<TrackController>();
        if (sensors == null) sensors = GetComponentInChildren<VirtualSensors>();
        if (yoloCamera == null) yoloCamera = GetComponentInChildren<SimulatedYoloCamera>();
        if (gripper == null) gripper = GetComponentInChildren<GripperController>();
        if (arena == null) arena = FindFirstObjectByType<ArenaEpisodeManager>();
        if (rosBridge == null) rosBridge = GetComponent<ROSBridge>();
        if (startAnchor == null) startAnchor = transform;

        startPosition = startAnchor.position;
        startYaw = startAnchor.eulerAngles.y;
        Debug.Log("ROBOTBRAIN INITIALIZED");

    }

    public override void OnEpisodeBegin()
    {
        episodeIndex++;
        holdTicks = 0;
        hasPrevDist = false;
        prevGas = 0f;
        prevSteer = 0f;
        burstDropoutRemaining = 0;
        sawBallThisEpisode = false;
        closeAttemptedNearBall = false;
        inMissRetry = false;
        missRetryTicks = 0;
        lastLoggedCmdMotionLatency = -1f;

        if (rb != null)
        {
#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = Vector3.zero;
#else
            rb.velocity = Vector3.zero;
#endif
            rb.angularVelocity = Vector3.zero;
        }

        gripper?.ResetGripper();
        yoloCamera?.ResetServo();
        track?.Move(0f, 0f);

        if (enableDomainRandomization && isTraining)
            ApplyDomainRandomization();
        else
        {
            batteryLevel = 1f;
            if (track != null) track.batteryScale = 1f;
        }

        if (arena != null)
        {
            arena.RandomizeEpisode();
            activeScenario = arena.LastScenarioId;
            startPosition = transform.position;
            startYaw = transform.eulerAngles.y;
        }
        else
        {
            transform.position = startPosition;
            transform.rotation = Quaternion.Euler(0f, startYaw, 0f);
            activeScenario = "default";
        }

        currentActionLatency = (enableActionLatency && isTraining) ? Random.Range(8, 14) : 0;
        actionBuffer.Clear();
        for (int i = 0; i < currentActionLatency; i++)
            actionBuffer.Enqueue(new float[] { 0f, 0f, 0f });

        if (verboseLogs)
        {
            Debug.Log($"[RobotBrain] Episode#{episodeIndex} scenario={activeScenario} " +
                      $"battery={batteryLevel:F2} mass={(rb != null ? rb.mass : 0f):F2} " +
                      $"latencySteps={currentActionLatency} moveSpeed={(track != null ? track.moveSpeed : 0f):F2}");
        }
    }

    private void ApplyDomainRandomization()
    {
        if (rb != null)
            rb.mass = Random.Range(1.0f, 4.0f);

        if (track != null)
        {
            track.moveSpeed = Random.Range(0.3f, 0.7f);
            track.turnSpeed = Random.Range(80f, 160f);
            track.smoothing = Random.Range(0.01f, 0.25f);
            track.maxLinearCmd = Random.Range(0.18f, 0.35f);
            batteryLevel = Random.Range(batteryRange.x, batteryRange.y);
            track.batteryScale = batteryLevel;
        }
    }

    public override void CollectObservations(VectorSensor sensor)
    {
        if (sensors == null || yoloCamera == null || gripper == null || rb == null)
        {
            for (int i = 0; i < 15; i++) sensor.AddObservation(0f);
            return;
        }

        float noiseUS = isTraining ? Random.Range(-0.05f, 0.05f) : 0f;
        float us = Mathf.Clamp01(sensors.ultrasonic + noiseUS);
        sensor.AddObservation(us);
        sensor.AddObservation(sensors.leftIR);
        sensor.AddObservation(sensors.rightIR);
        sensor.AddObservation(sensors.gripperIR);

        UpdateBurstDropout();
        bool yoloDropout = burstDropoutRemaining > 0;
        bool ballVisible = yoloCamera.seesBall && !yoloDropout;
        if (ballVisible) sawBallThisEpisode = true;

        sensor.AddObservation(ballVisible ? yoloCamera.normalizedAngle : 0f);
        sensor.AddObservation(ballVisible ? yoloCamera.normalizedDistance : 1f);
        sensor.AddObservation(yoloCamera.lastKnownBallDirection);
        sensor.AddObservation(ballVisible ? 1f : 0f);
        sensor.AddObservation(yoloCamera.cameraYaw);
        sensor.AddObservation(gripper.hasBall ? 1f : 0f);

        Vector3 displacement = transform.position - startPosition;
        sensor.AddObservation(Mathf.Clamp(displacement.x / 3f, -1f, 1f));
        sensor.AddObservation(Mathf.Clamp(displacement.z / 3f, -1f, 1f));
        sensor.AddObservation(transform.eulerAngles.y / 360f);

#if UNITY_6000_0_OR_NEWER
        float speed = rb.linearVelocity.magnitude;
#else
        float speed = rb.velocity.magnitude;
#endif
        sensor.AddObservation(Mathf.Clamp01(speed / 0.5f));

        float since = ballVisible ? 0f : Mathf.Clamp01(yoloCamera.TimeSinceLastDetection / 10f);
        if (yoloDropout) since = 1f;
        sensor.AddObservation(since);
    }

    private void UpdateBurstDropout()
    {
        if (burstDropoutRemaining > 0)
        {
            burstDropoutRemaining--;
            return;
        }

        if (!isTraining || rb == null) return;

#if UNITY_6000_0_OR_NEWER
        float ang = rb.angularVelocity.magnitude;
#else
        float ang = rb.angularVelocity.magnitude;
#endif
        if (ang > 0.5f && Random.value < 0.15f)
            burstDropoutRemaining = Random.Range(5, 16);
    }

    public override void OnActionReceived(ActionBuffers actions)
    {
        if (gripper != null && gripper.hasBall)
        {
            track?.Move(0f, 0f);
            holdTicks++;
            AddReward(holdShaping);
            if (holdTicks >= holdTicksToWin)
            {
                AddReward(successBonus);
                RecordGrabSuccess();
                if (verboseLogs)
                    Debug.Log($"[RobotBrain] SUCCESS grab scenario={activeScenario} bonus={successBonus}");
                EndEpisode();
            }
            return;
        }

        float rawGas = actions.ContinuousActions[0];
        float rawSteer = actions.ContinuousActions[1];
        float rawCam = actions.ContinuousActions[2];
        int gripCmd = actions.DiscreteActions[0];

        float gas, steering, cameraYawInput;
        if (isTraining && currentActionLatency > 0)
        {
            actionBuffer.Enqueue(new float[] { rawGas, rawSteer, rawCam });
            float[] delayed = actionBuffer.Dequeue();
            gas = delayed[0];
            steering = delayed[1];
            cameraYawInput = delayed[2];
        }
        else
        {
            gas = rawGas;
            steering = rawSteer;
            cameraYawInput = rawCam;
        }

        track?.Move(gas, steering);
        yoloCamera?.RotateCamera(cameraYawInput);

        if (gripCmd == 1)
        {
            gripper?.CloseGripper();
            if (yoloCamera != null && (yoloCamera.seesBall || sensors.gripperIR > 0.5f))
                closeAttemptedNearBall = true;
        }
        else if (gripCmd == 2)
        {
            gripper?.OpenGripper();
        }
        else
        {
            gripper?.SetCommand(0);
        }

        if (!isTraining && rosBridge != null)
        {
            rosBridge.PublishCommand(gas, steering);
            rosBridge.PublishCameraCmd(cameraYawInput);
            if (gripCmd != 0) rosBridge.PublishGripperCmd(gripCmd);
        }

        UpdateMissRetryFlag();
        CalculateRewards(gas, steering);
        LogCommandToMotionLatency();
    }

    private void UpdateMissRetryFlag()
    {
        bool visible = yoloCamera != null && yoloCamera.seesBall && burstDropoutRemaining <= 0;
        if (sawBallThisEpisode && closeAttemptedNearBall && !visible && gripper != null && !gripper.hasBall)
        {
            if (!inMissRetry)
            {
                inMissRetry = true;
                missRetryTicks = 40;
                if (verboseLogs)
                    Debug.Log("[RobotBrain] Miss-retry: saw ball, grab failed -> encourage backup+reorient");
            }
        }

        if (inMissRetry)
        {
            missRetryTicks--;
            if (missRetryTicks <= 0 || visible)
                inMissRetry = false;
        }
    }

    private void CalculateRewards(float gas, float steer)
    {
        AddReward(-timeCost);

        float dist = GetBallDistance();
        float us = sensors != null ? sensors.ultrasonic : 1f;

        if (dist >= 0f)
        {
            if (hasPrevDist)
            {
                float delta = prevBallDist - dist;
                float proximity = dist < nearBoostDist ? nearBoostMul : 1f;
                // Near wall: shrink approach reward instead of hard slap each step
                float usFactor = Mathf.Clamp01(us / Mathf.Max(ultrasonicSafe, 1e-3f));
                float approach = delta * approachScale * proximity * usFactor;
                AddReward(approach);
            }
            prevBallDist = dist;
            hasPrevDist = true;
        }

        float jerk = Mathf.Abs(gas - prevGas) + Mathf.Abs(steer - prevSteer);
        AddReward(-jerk * actionJerkCost);
        prevGas = gas;
        prevSteer = steer;

        if (gas < -0.05f)
            AddReward(gas * reverseCost);

        if (yoloCamera != null && yoloCamera.seesBall && burstDropoutRemaining <= 0 && gripper != null && !gripper.hasBall)
        {
            float align = 1f - Mathf.Abs(yoloCamera.normalizedAngle);
            AddReward(align * centeringScale);
        }

        // Critical only: both side IR while almost kissing wall + US very low
        if (sensors != null && sensors.ultrasonic < 0.12f && sensors.leftIR > 0.5f && sensors.rightIR > 0.5f)
            AddReward(-0.05f);

        if (inMissRetry)
        {
            if (gas < -0.1f) AddReward(missRetryBackupBonus);
            if (yoloCamera != null && Mathf.Abs(steer) > 0.2f)
            {
                float toLast = -Mathf.Sign(yoloCamera.lastKnownBallDirection) * steer;
                if (toLast > 0f) AddReward(missRetryReorientBonus * toLast);
            }
        }

        if (IsOutOfArena())
        {
            AddReward(-fallCost);
            if (verboseLogs) Debug.Log("[RobotBrain] FAIL out of arena");
            Academy.Instance.StatsRecorder.Add("Episode/OutOfArena", 1f, StatAggregationMethod.Sum);
            EndEpisode();
        }
    }

    private void RecordGrabSuccess()
    {
        var stats = Academy.Instance.StatsRecorder;
        stats.Add("Grab/SuccessTotal", 1f, StatAggregationMethod.Sum);
        stats.Add($"Grab/Success_{Sanitize(activeScenario)}", 1f, StatAggregationMethod.Sum);
        stats.Add("Grab/BatteryAtSuccess", batteryLevel, StatAggregationMethod.Average);
        stats.Add("Grab/LatencySteps", currentActionLatency, StatAggregationMethod.Average);
    }

    private static string Sanitize(string id)
    {
        if (string.IsNullOrEmpty(id)) return "unknown";
        char[] buf = id.ToCharArray();
        for (int i = 0; i < buf.Length; i++)
            if (!char.IsLetterOrDigit(buf[i])) buf[i] = '_';
        return new string(buf);
    }

    private void LogCommandToMotionLatency()
    {
        if (track == null || !verboseLogs) return;
        if (track.TimeOfFirstMotionAfterCommand < 0f) return;

        float latency = track.TimeOfFirstMotionAfterCommand - track.TimeOfLastCommand;
        if (latency < 0f || latency > 2f) return;
        if (Mathf.Abs(latency - lastLoggedCmdMotionLatency) < 0.02f) return;

        lastLoggedCmdMotionLatency = latency;
        Debug.Log($"[RobotBrain] Cmd->Motion latency={latency * 1000f:F0} ms " +
                  $"(simLatencySteps={currentActionLatency}, battery={batteryLevel:F2})");
        Academy.Instance.StatsRecorder.Add("Latency/CmdToMotionMs", latency * 1000f, StatAggregationMethod.Average);
    }

    private float GetBallDistance()
    {
        Transform ball = yoloCamera != null ? yoloCamera.targetBall : null;
        if (ball == null)
        {
            var go = GameObject.FindGameObjectWithTag("TargetBall");
            if (go != null) ball = go.transform;
        }
        if (ball == null) return -1f;
        Vector3 a = transform.position; a.y = 0f;
        Vector3 b = ball.position; b.y = 0f;
        return Vector3.Distance(a, b);
    }

    private bool IsOutOfArena()
    {
        if (transform.position.y < fallY) return true;
        Vector3 d = transform.position - startPosition;
        return Mathf.Abs(d.x) > arenaHalfExtent || Mathf.Abs(d.z) > arenaHalfExtent;
    }

    public override void Heuristic(in ActionBuffers actionsOut)
    {
        var c = actionsOut.ContinuousActions;

        c[0] = Input.GetKey(KeyCode.W) ? 1 :
        Input.GetKey(KeyCode.S) ? -1 : 0;

        c[1] = Input.GetKey(KeyCode.D) ? 1 :
               Input.GetKey(KeyCode.A) ? -1 : 0;

        if (Input.GetKey(KeyCode.K))
            c[2] = 1f;
        else if (Input.GetKey(KeyCode.J))
            c[2] = -1f;
        else
            c[2] = 0f;


        var d = actionsOut.DiscreteActions;

        if (Input.GetKey(KeyCode.Space))
            d[0] = 1;
        else if (Input.GetKey(KeyCode.LeftControl))
            d[0] = 2;
        else
            d[0] = 0;
    }
}
