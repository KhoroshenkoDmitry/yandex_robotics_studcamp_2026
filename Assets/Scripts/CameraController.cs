using UnityEngine;

public class CameraController : MonoBehaviour
{
    public float maxAngle = 60f;
    public float rotationSpeed = 90f;
    public float currentAngle = 0f;

    void Update()
    {
        transform.localRotation = Quaternion.Euler(0f, currentAngle, 0f);
    }

    public void SetServoInput(float input)
    {
        input = Mathf.Clamp(input, -1f, 1f);
        currentAngle += input * rotationSpeed * Time.deltaTime;
        currentAngle = Mathf.Clamp(currentAngle, -maxAngle, maxAngle);
    }

    public float GetNormalizedAngle()
    {
        return currentAngle / maxAngle;
    }
}