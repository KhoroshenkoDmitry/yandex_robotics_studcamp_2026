using UnityEngine;

public class GripperController : MonoBehaviour
{
    [Header("Points")]
    public Transform holdPoint;
    public Transform sensorPoint;

    [Header("Detection")]
    public string ballTag = "TargetBall";
    public float grabRadius = 0.08f;
    public LayerMask ballLayer;


    public bool hasBall { get; private set; }


    private Transform heldBall;
    private Rigidbody heldRb;
    private Collider heldCollider;


    private Vector3 savedWorldScale;

    private int command;



    // ==========================
    // API
    // ==========================

    public void SetCommand(int cmd)
    {
        command = cmd;
    }


    public void CloseGripper()
    {
        command = 1;
    }


    public void OpenGripper()
    {
        command = 2;
    }


    public void ResetGripper()
    {
        Release();
        command = 0;
    }



    private void FixedUpdate()
    {
        if (command == 1)
            TryGrab();

        if (command == 2)
            Release();
    }



    // ==========================
    // GRAB
    // ==========================


    private bool FindBall(out Collider ball)
    {
        ball = null;


        Transform p = sensorPoint != null
            ? sensorPoint
            : holdPoint;


        if (p == null)
            return false;


        Collider[] hits =
            Physics.OverlapSphere(
                p.position,
                grabRadius,
                ballLayer
            );


        foreach (Collider c in hits)
        {
            if (c.CompareTag(ballTag))
            {
                ball = c;
                return true;
            }
        }


        return false;
    }



    private void TryGrab()
    {
        if (hasBall)
            return;


        if (!FindBall(out Collider ball))
            return;



        heldBall = ball.transform;

        heldRb = heldBall.GetComponent<Rigidbody>();

        heldCollider = heldBall.GetComponent<Collider>();


        // сохраняем мировой размер
        savedWorldScale = heldBall.lossyScale;



        // выключаем физику

        if (heldRb)
        {
            heldRb.isKinematic = true;
            heldRb.useGravity = false;

            heldRb.linearVelocity = Vector3.zero;
            heldRb.angularVelocity = Vector3.zero;
        }


        if (heldCollider)
            heldCollider.enabled = false;



        Transform parent =
            holdPoint != null
            ? holdPoint
            : transform;



        // привязываем

        heldBall.SetParent(
            parent,
            false
        );


        heldBall.localPosition = Vector3.zero;
        heldBall.localRotation = Quaternion.identity;



        // восстанавливаем мировой размер
        RestoreWorldScale();



        hasBall = true;


        Debug.Log("BALL GRABBED");
    }




    private void RestoreWorldScale()
    {
        if (heldBall == null)
            return;


        Vector3 ps = heldBall.parent.lossyScale;


        heldBall.localScale =
            new Vector3(
                savedWorldScale.x / ps.x,
                savedWorldScale.y / ps.y,
                savedWorldScale.z / ps.z
            );
    }





    // ==========================
    // RELEASE
    // ==========================


    public void Release()
    {
        if (!hasBall || heldBall == null)
        {
            hasBall = false;
            return;
        }


        // сначала запоминаем мировой размер

        savedWorldScale = heldBall.lossyScale;



        heldBall.SetParent(
            null,
            true
        );


        heldBall.localScale =
            savedWorldScale;



        if (heldCollider)
            heldCollider.enabled = true;



        if (heldRb)
        {
            heldRb.isKinematic = false;
            heldRb.useGravity = true;

            heldRb.linearVelocity = Vector3.zero;
            heldRb.angularVelocity = Vector3.zero;
        }



        heldBall = null;
        heldRb = null;
        heldCollider = null;


        hasBall = false;


        Debug.Log("BALL RELEASED");
    }



    private void OnDrawGizmos()
    {
        if (sensorPoint)
        {
            Gizmos.color = Color.red;
            Gizmos.DrawWireSphere(
                sensorPoint.position,
                grabRadius
            );
        }


        if (holdPoint)
        {
            Gizmos.color = Color.green;
            Gizmos.DrawSphere(
                holdPoint.position,
                0.03f
            );
        }
    }
}