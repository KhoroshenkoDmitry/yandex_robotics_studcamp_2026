using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class TrackController : MonoBehaviour
{
    [Header("Calibrate")]
    public float moveSpeed = 0.57f;
    public float turnSpeed = 120f;
    public float maxLinearCmd = 0.25f;

    [Header("Differential Drive")]
    public float trackWidth = 0.35f;

    [Header("PWM")]
    public float speedToPwm = 200f;
    public float motorDeadzone = 30f;
    public float minMotorPwm = 50f;
    public float maxPwmStep = 15f;

    [Range(0.01f, 0.5f)]
    public float smoothing = 0.1f;


    [Header("Commands")]
    [Range(-1f, 1f)]
    public float gas;

    [Range(-1f, 1f)]
    public float steer;


    [Header("Testing")]
    public bool useKeyboard;


    [HideInInspector]
    public float batteryScale = 1f;


    public float LastAppliedLinearSpeed { get; private set; }

    public float TimeOfLastCommand { get; private set; }

    public float TimeOfFirstMotionAfterCommand { get; private set; } = -1f;



    private Rigidbody rb;

    private float prevLeftPwm;
    private float prevRightPwm;

    private bool awaitingMotion;



    public void Move(float g, float s)
    {
        gas = Mathf.Clamp(g, -1f, 1f);
        steer = Mathf.Clamp(s, -1f, 1f);

        TimeOfLastCommand = Time.time;

        awaitingMotion = true;
        TimeOfFirstMotionAfterCommand = -1f;
    }



    private void Awake()
    {
        rb = GetComponent<Rigidbody>();

        rb.isKinematic = false;

        rb.interpolation =
            RigidbodyInterpolation.Interpolate;

        rb.collisionDetectionMode =
            CollisionDetectionMode.Continuous;


        rb.constraints =
            RigidbodyConstraints.FreezeRotationX |
            RigidbodyConstraints.FreezeRotationZ;


#if UNITY_6000_0_OR_NEWER
        rb.linearDamping = 1.5f;
        rb.angularDamping = 2f;
#else
        rb.drag = 1.5f;
        rb.angularDrag = 2f;
#endif
    }



    private void Update()
    {
        if (useKeyboard)
        {
            Move(
                Input.GetAxisRaw("RobotForward"),
                Input.GetAxisRaw("RobotSteer")
            );
        }
    }




    private void FixedUpdate()
    {
        if (rb == null)
            rb = GetComponent<Rigidbody>();

        Debug.DrawRay(
    rb.worldCenterOfMass,
    Vector3.up,
    Color.red
);
        Debug.DrawRay(
    transform.position,
    transform.forward * 2f,
    Color.blue
);

        Debug.DrawRay(
            transform.position,
            transform.right * 2f,
            Color.red
        );
        float battery =
            Mathf.Clamp01(batteryScale);



        float g =
            Mathf.Clamp(gas, -1f, 1f);

        float s =
            Mathf.Clamp(steer, -1f, 1f);



        /*
         * Ограничение скорости команды.
         * Это то, что рандомизирует RobotBrain.
         */
        float maxSpeed =
            maxLinearCmd * battery;



        float linear =
            g * maxSpeed;



        /*
         * Дифференциальный привод:
         *
         * левый мотор
         * правый мотор
         */
        float leftCommand =
            linear - s * maxSpeed;


        float rightCommand =
            linear + s * maxSpeed;



        leftCommand =
            Mathf.Clamp(
                leftCommand,
                -maxSpeed,
                maxSpeed
            );


        rightCommand =
            Mathf.Clamp(
                rightCommand,
                -maxSpeed,
                maxSpeed
            );




        /*
         * PWM модель
         */

        float stepLimit =
            Mathf.Lerp(
                maxPwmStep,
                2f,
                Mathf.Clamp01(smoothing)
            );



        float leftPwm =
            ApplyMotorModel(
                leftCommand * speedToPwm,
                ref prevLeftPwm,
                stepLimit
            );


        float rightPwm =
            ApplyMotorModel(
                rightCommand * speedToPwm,
                ref prevRightPwm,
                stepLimit
            );



        float leftSpeed =
            leftPwm / speedToPwm;


        float rightSpeed =
            rightPwm / speedToPwm;



        /*
         * Реальная кинематика гусеничной платформы
         */

        float linearVelocity =
            (leftSpeed + rightSpeed) * 0.5f;



        float angularVelocity =
            (rightSpeed - leftSpeed)
            /
            Mathf.Max(trackWidth, 0.001f);



        LastAppliedLinearSpeed =
            linearVelocity;




        float dt =
            Time.fixedDeltaTime;



        Vector3 movement =
            transform.forward *
            linearVelocity *
            dt;


        movement.y = 0f;



        rb.MovePosition(
            rb.position + movement
        );



        rb.MoveRotation(
            rb.rotation *
            Quaternion.Euler(
                0f,
                angularVelocity *
                Mathf.Rad2Deg *
                dt,
                0f
            )
        );




#if UNITY_6000_0_OR_NEWER
        float speed =
            rb.linearVelocity.magnitude;
#else
        float speed =
            rb.velocity.magnitude;
#endif


        if (awaitingMotion && speed > 0.02f)
        {
            TimeOfFirstMotionAfterCommand =
                Time.time;

            awaitingMotion = false;
        }
    }





    private float ApplyMotorModel(
        float rawPwm,
        ref float previous,
        float stepLimit)
    {

        float sign =
            Mathf.Sign(rawPwm);


        float magnitude =
            Mathf.Abs(rawPwm);



        if (magnitude < motorDeadzone)
        {
            magnitude = 0f;
        }
        else if (magnitude < minMotorPwm)
        {
            magnitude = minMotorPwm;
        }



        magnitude =
            Mathf.Min(
                magnitude,
                100f
            );



        float target =
            sign * magnitude;



        previous +=
            Mathf.Clamp(
                target - previous,
                -stepLimit,
                stepLimit
            );


        return previous;
    }
}