using UnityEngine;

/// Slowly orbits the camera around the visualiser so the 3D shape reads well.
public class CameraOrbit : MonoBehaviour
{
    public Transform target;
    public float distance = 11f;
    public float height = 6f;
    public float speed = 6f;          // degrees per second
    public float bobAmount = 1f;      // gentle up/down drift

    float angle;

    void LateUpdate()
    {
        if (target == null) return;
        angle += speed * Time.deltaTime;
        float rad = angle * Mathf.Deg2Rad;
        float h = height + Mathf.Sin(Time.time * 0.2f) * bobAmount;
        transform.position = target.position + new Vector3(Mathf.Cos(rad) * distance, h, Mathf.Sin(rad) * distance);
        transform.LookAt(target.position);
    }
}
