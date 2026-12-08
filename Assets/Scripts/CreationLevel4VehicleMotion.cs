using UnityEngine;

/// <summary>
/// Smooth closed-loop vehicle motion for Creation Level 4 (Car, Truck, Train, Boat, Plane).
/// </summary>
public sealed class CreationLevel4VehicleMotion : MonoBehaviour
{
    private Vector3[] _waypoints;
    private float _speed;
    private int _currentIndex;
    private MeshCollider _terrain;
    private float _waterHeight;
    private bool _useAirborneAltitude;
    private bool _initialized;

    public void Initialize(Vector3[] waypoints, float speed, float startNormalizedProgress,
        MeshCollider terrain, float waterHeight, bool useAirborneAltitude = false)
    {
        if (waypoints == null || waypoints.Length < 2)
            return;

        _waypoints = waypoints;
        _speed = Mathf.Max(0.2f, speed);
        _terrain = terrain;
        _waterHeight = waterHeight;
        _useAirborneAltitude = useAirborneAltitude;
        _currentIndex = Mathf.Clamp(Mathf.FloorToInt(startNormalizedProgress * _waypoints.Length), 0, _waypoints.Length - 1);

        Vector3 startPos = SampleTargetPoint(_waypoints[_currentIndex]);
        transform.position = startPos;
        int nextIdx = (_currentIndex + 1) % _waypoints.Length;
        Vector3 nextTarget = SampleTargetPoint(_waypoints[nextIdx]);
        Vector3 dir = nextTarget - startPos;
        if (!_useAirborneAltitude)
            dir.y = 0f;
        if (dir.sqrMagnitude > 0.001f)
            transform.rotation = Quaternion.LookRotation(dir.normalized, Vector3.up);

        _currentIndex = nextIdx;
        _initialized = true;
    }

    private void Update()
    {
        if (!_initialized || _waypoints == null)
            return;

        Vector3 target = SampleTargetPoint(_waypoints[_currentIndex]);
        Vector3 toTarget = target - transform.position;
        Vector3 horizontal = _useAirborneAltitude ? toTarget : new Vector3(toTarget.x, 0f, toTarget.z);
        if (horizontal.sqrMagnitude < (_useAirborneAltitude ? 0.36f : 0.09f))
        {
            _currentIndex = (_currentIndex + 1) % _waypoints.Length;
            return;
        }

        Vector3 next = Vector3.MoveTowards(transform.position, target, _speed * Time.deltaTime);
        if (!_useAirborneAltitude)
            next = SampleGround(next);
        transform.position = next;

        if (horizontal.sqrMagnitude > 0.001f)
        {
            Quaternion desired = Quaternion.LookRotation(horizontal.normalized, Vector3.up);
            transform.rotation = Quaternion.RotateTowards(transform.rotation, desired, (_useAirborneAltitude ? 140f : 240f) * Time.deltaTime);
        }
    }

    private Vector3 SampleTargetPoint(Vector3 waypoint)
    {
        if (_useAirborneAltitude)
        {
            Vector3 ground = SampleGround(waypoint);
            return new Vector3(waypoint.x, Mathf.Max(ground.y + 0.15f, waypoint.y), waypoint.z);
        }

        return SampleGround(waypoint);
    }

    private Vector3 SampleGround(Vector3 position)
    {
        if (_terrain != null && _terrain.sharedMesh != null)
        {
            Bounds bounds = _terrain.bounds;
            Ray ray = new Ray(new Vector3(position.x, bounds.max.y + 50f, position.z), Vector3.down);
            if (_terrain.Raycast(ray, out RaycastHit hit, bounds.size.y + 100f))
            {
                position.y = hit.point.y + 0.05f;
                return position;
            }
        }

        position.y = _waterHeight;
        return position;
    }
}
