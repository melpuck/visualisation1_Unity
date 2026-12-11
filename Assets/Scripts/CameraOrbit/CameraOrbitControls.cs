using UnityEngine;

/// <summary>
/// Optional keyboard controls for CameraOrbit
/// Up / Down arrows   = raise / lower the camera
/// Left / Right arrows = orbit slower / faster (can go backwards)
/// [ and ]            = zoom in / out (field of view)
/// Shift + Up / Down  = move closer / further away
/// Changes ease in smoothly instead of jumping.
/// </summary>
[RequireComponent(typeof(CameraOrbit), typeof(Camera))]
public class CameraOrbitControls : MonoBehaviour
{
    public float heightChangeSpeed = 5f;
    public float orbitChangeSpeed = 10f;   // degrees per second, per second
    public float distanceChangeSpeed = 6f;
    public float fovChangeSpeed = 15f;
    [Tooltip("How quickly the camera catches up with your changes")]
    public float smoothing = 4f;

    public Vector2 heightLimits = new Vector2(0.5f, 40f);
    public Vector2 distanceLimits = new Vector2(3f, 60f);
    public Vector2 orbitSpeedLimits = new Vector2(-40f, 40f);
    public Vector2 fovLimits = new Vector2(20f, 100f);

    CameraOrbit _orbit;
    Camera _cam;
    float _height, _distance, _speed, _fov;

    void Start()
    {
        _orbit = GetComponent<CameraOrbit>();
        _cam = GetComponent<Camera>();
        _height = _orbit.height;
        _distance = _orbit.distance;
        _speed = _orbit.speed;
        _fov = _cam.fieldOfView;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        bool shift = VisInput.Held(KeyCode.LeftShift);

        if (VisInput.Held(KeyCode.UpArrow))
        {
            if (shift) _distance -= distanceChangeSpeed * dt; else _height += heightChangeSpeed * dt;
        }
        if (VisInput.Held(KeyCode.DownArrow))
        {
            if (shift) _distance += distanceChangeSpeed * dt; else _height -= heightChangeSpeed * dt;
        }
        if (VisInput.Held(KeyCode.LeftArrow)) _speed -= orbitChangeSpeed * dt;
        if (VisInput.Held(KeyCode.RightArrow)) _speed += orbitChangeSpeed * dt;
        if (VisInput.Held(KeyCode.LeftBracket)) _fov -= fovChangeSpeed * dt;
        if (VisInput.Held(KeyCode.RightBracket)) _fov += fovChangeSpeed * dt;

        _height = Mathf.Clamp(_height, heightLimits.x, heightLimits.y);
        _distance = Mathf.Clamp(_distance, distanceLimits.x, distanceLimits.y);
        _speed = Mathf.Clamp(_speed, orbitSpeedLimits.x, orbitSpeedLimits.y);
        _fov = Mathf.Clamp(_fov, fovLimits.x, fovLimits.y);

        // Ease towards the new values so the camera glides.
        float k = 1f - Mathf.Exp(-smoothing * dt);
        _orbit.height = Mathf.Lerp(_orbit.height, _height, k);
        _orbit.distance = Mathf.Lerp(_orbit.distance, _distance, k);
        _orbit.speed = Mathf.Lerp(_orbit.speed, _speed, k);
        _cam.fieldOfView = Mathf.Lerp(_cam.fieldOfView, _fov, k);
    }
}
