using UnityEngine;

public class ArenaEpisodeManager : MonoBehaviour
{
    [System.Serializable]
    public class BallSpawn
    {
        public string scenarioId = "open";
        public Transform point;
        [Range(0f, 1f)] public float weight = 1f;
    }

    public Transform ball;
    public BallSpawn[] spawns;

    public Transform robot;
    public Transform[] robotSpawnPoints;

    public bool randomizeRobotYaw = true;

    [Header("Ball Randomization")]
    [Range(0.5f, 1.5f)]
    public Vector2 ballScaleMultiplier = new Vector2(0.4f, 0.6f);

    public Vector2 ballMassRange = new Vector2(0.05f, 0.25f);

    private Vector3 initialBallScale;

    public string LastScenarioId { get; private set; } = "none";


    private void Awake()
    {
        if (ball != null)
            initialBallScale = ball.localScale;
    }


    public void RandomizeEpisode()
    {
        // ===== ROBOT SPAWN =====

        if (robot != null &&
            robotSpawnPoints != null &&
            robotSpawnPoints.Length > 0)
        {
            var rp = robotSpawnPoints[Random.Range(0, robotSpawnPoints.Length)];

            if (rp != null)
            {
                robot.position = rp.position;

                float yaw = randomizeRobotYaw
                    ? Random.Range(0f, 360f)
                    : rp.eulerAngles.y;

                robot.rotation = Quaternion.Euler(0f, yaw, 0f);
            }
        }


        // ===== BALL SPAWN =====

        if (ball == null)
            return;


        var spawn = PickSpawn();

        if (spawn != null && spawn.point != null)
        {
            ball.position = spawn.point.position + Vector3.up * 0.05f;
            LastScenarioId = spawn.scenarioId;
        }
        else
        {
            LastScenarioId = "default";
        }


        // ===== BALL SCALE RANDOMIZATION =====

        float multiplier = Random.Range(
            ballScaleMultiplier.x,
            ballScaleMultiplier.y
        );

        ball.localScale = initialBallScale * multiplier;



        // ===== BALL PHYSICS RANDOMIZATION =====

        Rigidbody rb = ball.GetComponent<Rigidbody>();

        if (rb != null)
        {
            rb.isKinematic = false;

            rb.mass = Random.Range(
                ballMassRange.x,
                ballMassRange.y
            );


#if UNITY_6000_0_OR_NEWER
            rb.linearVelocity = Vector3.zero;
#else
            rb.velocity = Vector3.zero;
#endif

            rb.angularVelocity = Vector3.zero;
        }


        Collider col = ball.GetComponent<Collider>();

        if (col != null)
            col.enabled = true;


        ball.SetParent(null, true);
    }



    private BallSpawn PickSpawn()
    {
        if (spawns == null || spawns.Length == 0)
            return null;


        float sum = 0f;

        foreach (var s in spawns)
            sum += Mathf.Max(0.01f, s.weight);


        float r = Random.value * sum;

        float acc = 0f;


        foreach (var s in spawns)
        {
            acc += Mathf.Max(0.01f, s.weight);

            if (r <= acc)
                return s;
        }


        return spawns[spawns.Length - 1];
    }
}