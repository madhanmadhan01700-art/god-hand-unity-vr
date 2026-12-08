using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Lightweight Level 2-only life behavior for the imported creature models.
/// The source packs contain no Animator Controllers or animation clips, so
/// motion is procedural and only begins for accepted/restored creatures.
/// </summary>
public sealed class CreationLevel2CreatureLife : MonoBehaviour
{
    private const int WalkableAreaMask = 1 << 0;

    private struct SolidObstacle
    {
        public Vector3 center;
        public float radius;
        public float minY;
        public float maxY;
    }

    private struct FailedTarget
    {
        public Vector2 xz;
        public float expiresAt;
    }

    private struct WaterTriangle2D
    {
        public Vector2 a;
        public Vector2 b;
        public Vector2 c;
        public float minX;
        public float maxX;
        public float minZ;
        public float maxZ;
    }

    private struct JointMotion
    {
        public Transform transform;
        public Quaternion restRotation;
        public Vector3 localAxis;
        public float amplitude;
        public float phaseOffset;
        public float idleGrazeTilt;
        public float tailFreqMult;
        public float wingSign;
    }

    private static readonly List<CreationLevel2CreatureLife> ActiveCreatures =
        new List<CreationLevel2CreatureLife>();
#if UNITY_EDITOR
    private static readonly HashSet<CreationCreatureKind> DiagnosticKinds =
        new HashSet<CreationCreatureKind>();
#endif

    private CreationCreatureKind _kind;
    private MeshCollider _terrain;
    private Renderer _pondSurface;
    private SphereCollider _fishZone;
    private Renderer[] _renderers;
    private Transform _visualRoot;
    private Vector3 _visualBasePosition;
    private Quaternion _visualBaseRotation;
    private readonly List<JointMotion> _jointMotions = new List<JointMotion>();
    private static readonly List<SolidObstacle> SharedSolidObstacles = new List<SolidObstacle>();
    private static readonly List<WaterTriangle2D> SharedRiverTriangles = new List<WaterTriangle2D>();
    private static readonly List<Vector3> SharedWalkablePoints = new List<Vector3>();
    private static int _obstacleCacheSceneHandle;
    private static bool _obstacleCacheBuilt;
    private static int _waterCacheSceneHandle;
    private static bool _waterCacheBuilt;
    private static int _navMeshSceneHandle;
    private static bool _navMeshBuilt;
    private static bool _navMeshBuildAttempted;
    private static NavMeshData _runtimeNavMeshData;
    private static NavMeshDataInstance _runtimeNavMeshInstance;
    private static Vector2 _pondCenterXZ;
    private static Vector2 _pondRadiiXZ;
    private static bool _hasPondBounds;
    private static bool _loggedShallowPondNotice;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticCaches()
    {
        ActiveCreatures.Clear();
#if UNITY_EDITOR
        DiagnosticKinds.Clear();
#endif
        SharedSolidObstacles.Clear();
        SharedRiverTriangles.Clear();
        SharedWalkablePoints.Clear();
        _obstacleCacheSceneHandle = 0;
        _obstacleCacheBuilt = false;
        _waterCacheSceneHandle = 0;
        _waterCacheBuilt = false;
        _navMeshSceneHandle = 0;
        _navMeshBuilt = false;
        _navMeshBuildAttempted = false;
        if (_runtimeNavMeshInstance.valid)
            NavMesh.RemoveNavMeshData(_runtimeNavMeshInstance);
        _runtimeNavMeshInstance = default;
        if (_runtimeNavMeshData != null)
        {
            Destroy(_runtimeNavMeshData);
            _runtimeNavMeshData = null;
        }
        _pondCenterXZ = Vector2.zero;
        _pondRadiiXZ = Vector2.zero;
        _hasPondBounds = false;
        _loggedShallowPondNotice = false;
    }

    private Vector3 _habitatCenter;
    private Vector3 _roamCenter;
    private Vector3 _target;
    private Vector3 _detourWaypoint;
    private NavMeshPath _navPath;
    private Vector3[] _pathCorners;
    private int _pathCornerIndex;
    private Vector3 _lastProgressPos;
    private float _progressCheckTimer;
    private float _detourTimer;
    private bool _usingDetour;
    private readonly List<FailedTarget> _recentFailedTargets = new List<FailedTarget>(8);
    private Vector3 _fishBoundsCenter;
    private Vector3 _fishHalfBounds;
    private float _fishSwimY;
    private float _fishMinY;
    private float _fishMaxY;
    private float _groundOffset;
    private float _obstacleCheckRemaining;
    private float _bodyRadius = 0.35f;
    private float _roamRadius;
    private float _speed;
    private float _baseSpeed;
    private float _panicTimeRemaining;
    private float _panicSpeedMultiplier = 1f;
    private float _idleRemaining;
    private float _clock;
    private bool _authorized;
    private bool _initialized;
    private bool _externalDriverControlled;
    private bool _hasTarget;
    private bool _pathUsesNavMesh;
    private float _nextTargetAttemptTime;
    private float _recoveryStuckTimer;
    private bool _birdAirborne;
    private float _birdStateTimer;
    private float _birdCruiseAltitude = 4.5f;
    private float _birdBankAngle;
#if UNITY_EDITOR
    private bool _diagnosticRepresentative;
    private float _nextDiagnosticTime;
    private Vector3 _diagnosticPreviousPosition;
    private bool _hasDiagnosticPreviousPosition;
#endif

    private void Awake()
    {
        if (!_authorized || !_initialized)
            enabled = false;
    }

    private void OnEnable()
    {
        if (!_authorized || !_initialized || _externalDriverControlled)
        {
            enabled = false;
            return;
        }

        if (!ActiveCreatures.Contains(this))
            ActiveCreatures.Add(this);
    }

    public void Initialize(CreationLevel2Controller owner, CreationCreatureKind kind, MeshCollider terrain,
        Renderer pondSurface, SphereCollider fishZone, Vector3 habitatCenter)
    {
        if (owner == null)
        {
            enabled = false;
            return;
        }

        InitializeInternal(kind, terrain, pondSurface, fishZone, habitatCenter);
    }

    /// <summary>Read-only continuity initializer used by Destroyer Mode without requiring CreationLevel2Controller.</summary>
    public void InitializeForReadOnlyContinuity(CreationCreatureKind kind, MeshCollider terrain,
        Renderer pondSurface, Vector3 habitatCenter)
    {
        InitializeInternal(kind, terrain, pondSurface, null, habitatCenter);
    }

    /// <summary>
    /// Prepares shared obstacle/NavMesh data and procedural limb animation for Destroyer Human civilians
    /// while leaving locomotion under DestroyerCivilianEmergencyAI.
    /// </summary>
    public void InitializeHumanVisualAndNavMeshOnly(MeshCollider terrain, Renderer pondSurface)
    {
        if (_initialized)
            return;

        _externalDriverControlled = true;
        _authorized = true;
        _kind = CreationCreatureKind.Human;
        _terrain = terrain;
        _pondSurface = pondSurface;
        _fishZone = null;
        _habitatCenter = transform.position;
        _renderers = GetComponentsInChildren<Renderer>(true);
        _visualRoot = transform.childCount > 0 ? transform.GetChild(0) : transform;
        _visualBasePosition = _visualRoot.localPosition;
        _visualBaseRotation = _visualRoot.localRotation;
        _clock = Random.Range(0f, 4f);
        _roamRadius = 48.0f;
        _speed = 1.05f;
        _baseSpeed = _speed;

        CacheProceduralJoints();
        ApplyNaturalColorVariation();
        CalculateBodySize();
        CollectEnvironmentObstacles();
        CollectWaterHazards();
        EnsureRuntimeNavMesh();

        _initialized = true;
        enabled = false;
    }

    /// <summary>Steps procedural skeletal limb gait animation when driven externally by CivilianEmergencyAI.</summary>
    public void StepExternalAnimation(float deltaTime, bool moving, float speedScale = 1f)
    {
        if (!_initialized)
            return;
        _clock += deltaTime * Mathf.Clamp(speedScale, 0.25f, 3.0f);
        Animate(moving);
    }

    public static bool IsNavMeshReadyForScene(int sceneHandle) =>
        _navMeshBuilt && _navMeshSceneHandle == sceneHandle;

    public static IReadOnlyList<Vector3> GetSharedWalkablePoints() => SharedWalkablePoints;

    public static bool IsSolidObstacleAtPosition(Vector3 worldPos, float clearance) =>
        IsSolidObstacleAt(worldPos, clearance, true);

    public static bool IsWaterHazardAtPosition(Vector3 worldPos, float clearance) =>
        IsWaterHazard(worldPos, clearance);

    public bool TryGetTerrainHeightAt(Vector3 position, out float groundY)
    {
        if (TryGetTerrainSurface(position, out RaycastHit hit))
        {
            groundY = hit.point.y;
            return true;
        }
        groundY = 0f;
        return false;
    }

    /// <summary>Temporarily boosts speed and scatters the creature away from a Destroyer Mode hazard.</summary>
    public void TriggerDisasterPanic(Vector3 hazardOrigin, float duration = 3.0f, float speedMultiplier = 1.9f)
    {
        if (!_initialized)
            return;

        _panicTimeRemaining = Mathf.Max(_panicTimeRemaining, duration);
        _panicSpeedMultiplier = Mathf.Max(_panicSpeedMultiplier, speedMultiplier);
        _idleRemaining = 0f;

        if (_kind == CreationCreatureKind.Bird)
        {
            if (!_birdAirborne)
            {
                _birdAirborne = true;
                _birdStateTimer = Mathf.Max(_birdStateTimer, 10f);
                _birdCruiseAltitude = Mathf.Max(_birdCruiseAltitude, 5.2f);
                _hasTarget = false;
            }
            return;
        }

        if (_kind == CreationCreatureKind.Fish)
        {
            _hasTarget = false;
            return;
        }

        Vector3 away = transform.position - hazardOrigin;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
            away = Random.insideUnitSphere;
        away.y = 0f;
        if (away.sqrMagnitude < 0.0001f)
            away = Vector3.forward;

        Vector3 fleeGoal = transform.position + away.normalized * Mathf.Clamp(_roamRadius * 0.45f, 4f, 12f);
        if (TryGetTerrainSurface(fleeGoal, out RaycastHit hit))
        {
            fleeGoal.y = hit.point.y + _groundOffset;
            _target = fleeGoal;
            _pathCorners = null;
            _pathCornerIndex = 0;
            _pathUsesNavMesh = false;
            _hasTarget = true;
        }
        else
        {
            _hasTarget = false;
        }
    }

    private void InitializeInternal(CreationCreatureKind kind, MeshCollider terrain,
        Renderer pondSurface, SphereCollider fishZone, Vector3 habitatCenter)
    {
        if (_initialized)
            return;

        _authorized = true;
        _kind = kind;
        _terrain = terrain;
        _pondSurface = pondSurface;
        _fishZone = fishZone;
        _habitatCenter = habitatCenter;
        _renderers = GetComponentsInChildren<Renderer>(true);
        _visualRoot = transform.childCount > 0 ? transform.GetChild(0) : transform;
        _visualBasePosition = _visualRoot.localPosition;
        _visualBaseRotation = _visualRoot.localRotation;
        _clock = Random.Range(0f, 4f);
        CacheProceduralJoints();
        ApplyNaturalColorVariation();

        switch (_kind)
        {
            case CreationCreatureKind.Human:
                _roamRadius = 48.0f;
                _speed = 1.05f * Random.Range(0.85f, 1.32f);
                break;
            case CreationCreatureKind.Dog:
                _roamRadius = 20.0f;
                _speed = 1.35f * Random.Range(0.85f, 1.35f);
                break;
            case CreationCreatureKind.Cat:
                _roamRadius = 16.0f;
                _speed = 0.95f * Random.Range(0.85f, 1.30f);
                break;
            case CreationCreatureKind.Cow:
                _roamRadius = 24.0f;
                _speed = 0.72f * Random.Range(0.85f, 1.28f);
                break;
            case CreationCreatureKind.Goat:
                _roamRadius = 20.0f;
                _speed = 0.88f * Random.Range(0.85f, 1.32f);
                break;
            case CreationCreatureKind.Bird:
                _roamRadius = 28.0f;
                _speed = 2.85f * Random.Range(0.90f, 1.25f);
                _birdAirborne = true;
                _birdCruiseAltitude = Random.Range(3.2f, 7.8f);
                _birdStateTimer = Random.Range(8f, 18f);
                break;
            case CreationCreatureKind.Fish:
                _roamRadius = 0f;
                _speed = 0.62f * Random.Range(0.85f, 1.32f);
                break;
        }

        _baseSpeed = _speed;
        CalculateBodySize();
        CollectEnvironmentObstacles();
        CollectWaterHazards();
        if (_kind == CreationCreatureKind.Bird)
        {
            EnsureRuntimeNavMesh();
            _navPath = new NavMeshPath();
            InitializeBirdFlight();
        }
        else if (IsGroundCreature(_kind))
        {
            EnsureRuntimeNavMesh();
            _navPath = new NavMeshPath();
            InitializeGroundMovement();
        }
        else
            InitializeSwimming();

        _idleRemaining = Random.Range(0.05f, 1.5f);
        _initialized = true;
        enabled = true;
        if (!ActiveCreatures.Contains(this))
            ActiveCreatures.Add(this);
#if UNITY_EDITOR
        if (DiagnosticKinds.Add(_kind))
            _diagnosticRepresentative = true;
        _nextDiagnosticTime = Time.time + 1f;
        _diagnosticPreviousPosition = transform.position;
        _hasDiagnosticPreviousPosition = true;
        LogRuntimeDiagnostic("initialized");
#endif
    }

    private void OnDisable()
    {
        ActiveCreatures.Remove(this);
    }

    private void Update()
    {
        if (!_authorized || !_initialized)
        {
            enabled = false;
            return;
        }

        float deltaTime = Time.deltaTime;
        _clock += deltaTime;
        if (_panicTimeRemaining > 0f)
        {
            _panicTimeRemaining -= deltaTime;
            _speed = _baseSpeed * _panicSpeedMultiplier;
            if (_panicTimeRemaining <= 0f)
            {
                _panicTimeRemaining = 0f;
                _panicSpeedMultiplier = 1f;
                _speed = _baseSpeed;
            }
        }

        bool moving;
        switch (_kind)
        {
            case CreationCreatureKind.Fish:
                moving = UpdateSwimming(deltaTime);
                break;
            case CreationCreatureKind.Bird:
                moving = UpdateBirdFlightAndPerch(deltaTime);
                break;
            default:
                moving = UpdateGroundMovement(deltaTime);
                break;
        }

        Animate(moving);
#if UNITY_EDITOR
        if (_diagnosticRepresentative && Time.time >= _nextDiagnosticTime)
        {
            _nextDiagnosticTime = Time.time + 3f;
            LogRuntimeDiagnostic(moving ? "moving" : "idle-or-blocked");
        }
#endif
    }

    private void InitializeBirdFlight()
    {
        _groundOffset = GetGroundOffset();
        _roamCenter = _habitatCenter;
        float groundY = TryGetTerrainSurface(transform.position, out RaycastHit hit) ? hit.point.y : transform.position.y;
        Vector3 startPos = transform.position;
        startPos.y = groundY + _birdCruiseAltitude;
        transform.position = startPos;
        _birdAirborne = true;
        _hasTarget = false;
    }

    private bool UpdateBirdFlightAndPerch(float deltaTime)
    {
        _birdStateTimer -= deltaTime;

        if (!_birdAirborne)
        {
            // Landed/perching on clear terrain: look around briefly, then take off
            if (_birdStateTimer <= 0f)
            {
                _birdAirborne = true;
                _birdStateTimer = Random.Range(10f, 18f);
                _birdCruiseAltitude = Random.Range(3.4f, 8.2f);
                _hasTarget = false;
                return true;
            }
            return false;
        }

        if (!_hasTarget)
        {
            for (int i = 0; i < 16; i++)
            {
                float ang = Random.Range(0f, Mathf.PI * 2f);
                float dist = Random.Range(7f, _roamRadius);
                Vector3 c = _roamCenter + new Vector3(Mathf.Cos(ang) * dist, 0f, Mathf.Sin(ang) * dist);
                if (TryGetTerrainSurface(c, out RaycastHit th))
                {
                    // During the last ~3s before landing, descend toward clear meadow perching ground
                    bool descendingToPerch = _birdStateTimer < 3.0f && !IsWaterHazard(th.point, _bodyRadius + 0.35f) && th.normal.y > 0.85f;
                    c.y = descendingToPerch ? th.point.y + _groundOffset : th.point.y + _birdCruiseAltitude;
                    _target = c;
                    _hasTarget = true;
                    break;
                }
            }
            if (!_hasTarget)
            {
                _target = _roamCenter + Vector3.up * _birdCruiseAltitude;
                _hasTarget = true;
            }
        }

        Vector3 toTarget = _target - transform.position;
        float distRemaining = toTarget.magnitude;
        if (distRemaining < 0.45f)
        {
            _hasTarget = false;
            if (_birdStateTimer <= 0f && TryGetGround(transform.position, out RaycastHit groundHit) && !IsWaterHazard(groundHit.point, _bodyRadius + 0.3f))
            {
                Vector3 landed = groundHit.point;
                landed.y += _groundOffset;
                transform.position = landed;
                _birdAirborne = false;
                _birdStateTimer = Random.Range(3.5f, 7.0f);
                _birdBankAngle = 0f;
                return false;
            }
            return true;
        }

        Vector3 dir = toTarget / distRemaining;
        if (IsAirborneBlocked(dir, 1.4f))
        {
            dir = (Quaternion.Euler(0f, 75f, 0f) * dir + Vector3.up * 0.25f).normalized;
            _hasTarget = false;
        }

        Vector3 next = Vector3.MoveTowards(transform.position, _target, _speed * deltaTime);
        if (TryGetTerrainSurface(next, out RaycastHit surf))
        {
            float minY = surf.point.y + (_birdStateTimer < 3.0f ? _groundOffset : 2.2f);
            if (next.y < minY) next.y = minY;
        }
        transform.position = next;

        Vector3 flatDir = new Vector3(dir.x, 0f, dir.z);
        if (flatDir.sqrMagnitude > 0.001f)
        {
            float signedTurn = Vector3.SignedAngle(transform.forward, flatDir.normalized, Vector3.up);
            _birdBankAngle = Mathf.Lerp(_birdBankAngle, Mathf.Clamp(-signedTurn * 0.55f, -24f, 24f), 4f * deltaTime);
            FaceDirection(flatDir.normalized, deltaTime, 130f);
        }
        return true;
    }

    private void InitializeGroundMovement()
    {
        _groundOffset = GetGroundOffset();
        if (TryGetGround(transform.position, out RaycastHit hit))
        {
            Vector3 position = transform.position;
            position.y = hit.point.y + _groundOffset;
            transform.position = position;
        }
        else if (TryGetTerrainSurface(transform.position, out RaycastHit terrainHit))
        {
            Vector3 position = transform.position;
            position.y = terrainHit.point.y + _groundOffset;
            transform.position = position;
        }

        _roamCenter = _habitatCenter;
        ResolveInitialOverlap();
        _roamCenter = transform.position;
        _lastProgressPos = transform.position;
        _progressCheckTimer = 1.4f;
        _obstacleCheckRemaining = Random.Range(0f, 0.2f);
    }

    private void InitializeSwimming()
    {
        Bounds waterBounds;
        if (_pondSurface != null)
        {
            waterBounds = _pondSurface.bounds;
        }
        else if (_fishZone != null)
        {
            waterBounds = _fishZone.bounds;
        }
        else
        {
            waterBounds = new Bounds(transform.position, new Vector3(4f, 0.5f, 5f));
            Debug.LogWarning("[CreationLevel2Life] Fish pond renderer and placement zone are missing; using a small fallback swim area.", this);
        }

        _fishBoundsCenter = waterBounds.center;
        Bounds creatureBounds = GetCombinedBounds();
        float creatureExtentXZ = Mathf.Max(creatureBounds.extents.x, creatureBounds.extents.z);

        _fishHalfBounds = new Vector3(
            Mathf.Max(0.35f, waterBounds.extents.x - creatureExtentXZ - 0.38f),
            0f,
            Mathf.Max(0.35f, waterBounds.extents.z - creatureExtentXZ - 0.38f));

        float rendererBottomOffset = creatureBounds.min.y - transform.position.y;
        float rendererTopOffset = creatureBounds.max.y - transform.position.y;
        float surfaceY = waterBounds.max.y;
        float bankClearY = waterBounds.min.y + 0.035f;

        if (TryGetTerrainSurface(transform.position, out RaycastHit pondFloor))
        {
            float safeFloorY = Mathf.Max(pondFloor.point.y + 0.02f, bankClearY);
            _fishMinY = safeFloorY - rendererBottomOffset;
            _fishMaxY = surfaceY - 0.015f - rendererTopOffset;
            if (_fishMinY > _fishMaxY)
            {
                _fishMaxY = _fishMinY;
                if (!_loggedShallowPondNotice)
                {
                    _loggedShallowPondNotice = true;
                    Debug.LogWarning("[CreationLevel2Life] Pond depth is close to Fish model bounds; keeping fish above pond floor inside water.", this);
                }
            }
        }
        else
        {
            _fishMinY = bankClearY - rendererBottomOffset;
            _fishMaxY = Mathf.Max(_fishMinY, surfaceY - 0.015f - rendererTopOffset);
        }

        if (_fishMinY > _fishMaxY)
            _fishMinY = _fishMaxY;
        _fishSwimY = (_fishMinY + _fishMaxY) * 0.5f;

        Vector3 position = ClampToPondEllipse(transform.position);
        position.y = Mathf.Clamp(_fishSwimY, _fishMinY, _fishMaxY);
        transform.position = position;
        _roamCenter = position;
    }

    private void CalculateBodySize()
    {
        if (_renderers == null || _renderers.Length == 0)
            return;

        Bounds bounds = GetCombinedBounds();
        _bodyRadius = Mathf.Clamp(Mathf.Max(bounds.extents.x, bounds.extents.z), 0.22f, 0.85f);
    }

    private Bounds GetCombinedBounds()
    {
        if (_renderers == null || _renderers.Length == 0)
            return new Bounds(transform.position, Vector3.one * 0.5f);

        Bounds bounds = _renderers[0].bounds;
        for (int i = 1; i < _renderers.Length; i++)
            if (_renderers[i] != null)
                bounds.Encapsulate(_renderers[i].bounds);
        return bounds;
    }

    private float GetGroundOffset()
    {
        Bounds bounds = GetCombinedBounds();
        return transform.position.y - bounds.min.y;
    }

    private void ResolveInitialOverlap()
    {
        if (IsPositionAvailable(transform.position, true))
            return;

        if (TryFindClearGroundNear(transform.position, out Vector3 clearNearOriginal, true) ||
            TryFindClearGroundNear(transform.position, out clearNearOriginal, false))
        {
            transform.position = clearNearOriginal;
            return;
        }

        if ((_habitatCenter - transform.position).sqrMagnitude > 0.04f &&
            (TryFindClearGroundNear(_habitatCenter, out Vector3 clearNearHabitat, true) ||
             TryFindClearGroundNear(_habitatCenter, out clearNearHabitat, false)))
        {
            transform.position = clearNearHabitat;
            return;
        }

        if (TryFindNearestSharedWalkablePoint(transform.position, out Vector3 clearShared))
        {
            clearShared.y += _groundOffset;
            transform.position = clearShared;
            return;
        }

        Debug.LogWarning("[CreationLevel2Life] Could not find a clear nearby start point for " + name + ".", this);
    }

    private bool TryFindClearGroundNear(Vector3 origin, out Vector3 result, bool enforceCreatureSpacing = true)
    {
        const int maxRings = 36;
        const int samplesPerRing = 16;

        for (int ring = 1; ring <= maxRings; ring++)
        {
            float radius = ring * 0.85f;
            float angleOffset = (ring % 2) * (Mathf.PI / samplesPerRing);
            for (int i = 0; i < samplesPerRing; i++)
            {
                float angle = angleOffset + i * Mathf.PI * 2f / samplesPerRing;
                Vector3 candidate = origin + new Vector3(Mathf.Cos(angle) * radius, 0f, Mathf.Sin(angle) * radius);
                if (!TryGetGround(candidate, out RaycastHit hit))
                    continue;

                candidate.y = hit.point.y + _groundOffset;
                if (enforceCreatureSpacing ? !IsPositionAvailable(candidate, false) :
                    (IsWaterHazard(candidate, _bodyRadius + 0.22f) || IsSolidObstacleAt(candidate, _bodyRadius + 0.22f, IsGroundCreature(_kind))))
                    continue;

                result = candidate;
                return true;
            }
        }

        result = origin;
        return false;
    }

    private bool TryFindNearestSharedWalkablePoint(Vector3 origin, out Vector3 bestPoint)
    {
        bestPoint = origin;
        float bestDistSq = float.MaxValue;
        bool found = false;
        for (int i = 0; i < SharedWalkablePoints.Count; i++)
        {
            Vector3 p = SharedWalkablePoints[i];
            if (IsWaterHazard(p, _bodyRadius + 0.22f) || IsSolidObstacleAt(p, _bodyRadius + 0.22f, true))
                continue;
            float dSq = (p - origin).sqrMagnitude;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                bestPoint = p;
                found = true;
            }
        }
        return found;
    }

    private bool IsPositionAvailable(Vector3 candidate, bool includeGroundCheck)
    {
        if (IsGroundCreature(_kind))
        {
            if (TryGetGround(candidate, out RaycastHit groundHit))
            {
                if (groundHit.normal.y < 0.80f || IsPointUnderOverheadSolid(groundHit.point))
                    return false;
            }
            else if (includeGroundCheck)
            {
                return false;
            }
        }

        if (IsGroundCreature(_kind) && IsWaterHazard(candidate, _bodyRadius + 0.22f))
            return false;

        if (IsSolidObstacleAt(candidate, _bodyRadius + 0.22f, IsGroundCreature(_kind)))
            return false;

        for (int i = 0; i < ActiveCreatures.Count; i++)
        {
            CreationLevel2CreatureLife other = ActiveCreatures[i];
            if (other == null || other == this)
                continue;

            float separation = _bodyRadius + other._bodyRadius + 0.2f;
            Vector2 delta = new Vector2(candidate.x - other.transform.position.x, candidate.z - other.transform.position.z);
            if (delta.sqrMagnitude < separation * separation)
                return false;
        }

        return true;
    }

    private bool UpdateGroundMovement(float deltaTime)
    {
        if (_idleRemaining > 0f)
        {
            _idleRemaining -= deltaTime;
            return false;
        }

        if (IsInsideSolidOrOffMesh(out Vector3 recoveryDirection))
        {
            _recoveryStuckTimer += deltaTime;
            Vector3 recoverStep = transform.position + recoveryDirection * (_speed * deltaTime);
            // Step outward along terrain surface even while clearing the outer fringe of an obstacle.
            if (TryGetTerrainSurface(recoverStep, out RaycastHit recoverHit))
            {
                recoverStep.y = Mathf.MoveTowards(transform.position.y, recoverHit.point.y + _groundOffset, 6f * deltaTime);
                transform.position = recoverStep;
                FaceDirection(recoveryDirection, deltaTime, 360f);
                InvalidateCurrentPath(false);
                if (_recoveryStuckTimer > 2.5f && TryFindNearestSharedWalkablePoint(transform.position, out Vector3 safeSpot))
                {
                    safeSpot.y += _groundOffset;
                    transform.position = safeSpot;
                    _recoveryStuckTimer = 0f;
                }
                return true;
            }
        }
        else
        {
            _recoveryStuckTimer = 0f;
        }

        if (!_hasTarget)
        {
            if (Time.time < _nextTargetAttemptTime)
            {
                _idleRemaining = Mathf.Max(_idleRemaining, 0.15f);
                return false;
            }

            if (!ChooseGroundTarget())
            {
                // Retry at a modest cadence instead of spending every frame on path queries.
                _nextTargetAttemptTime = Time.time + 0.45f;
                _idleRemaining = 0.15f;
                return false;
            }
        }

        if (_usingDetour)
        {
            _detourTimer -= deltaTime;
            if (_detourTimer <= 0f || Vector2.Distance(new Vector2(transform.position.x, transform.position.z),
                    new Vector2(_detourWaypoint.x, _detourWaypoint.z)) < 0.25f)
            {
                _usingDetour = false;
                InvalidateCurrentPath(true);
                return false;
            }
        }

        Vector3 currentWaypoint = _usingDetour
            ? _detourWaypoint
            : (_pathCorners != null && _pathCornerIndex < _pathCorners.Length ? _pathCorners[_pathCornerIndex] : _target);

        Vector3 horizontal = currentWaypoint - transform.position;
        horizontal.y = 0f;
        if (!_usingDetour && horizontal.sqrMagnitude < 0.09f)
        {
            if (_pathCorners != null && _pathCornerIndex + 1 < _pathCorners.Length)
            {
                _pathCornerIndex++;
                currentWaypoint = _pathCorners[_pathCornerIndex];
                horizontal = currentWaypoint - transform.position;
                horizontal.y = 0f;
            }
            else
            {
                _hasTarget = false;
                _idleRemaining = Random.Range(0.7f, 2.2f);
                return false;
            }
        }

        if (horizontal.sqrMagnitude < 0.0001f)
            return false;

        Vector3 rawDirection = horizontal.normalized;
        Vector3 direction = ApplyCreatureSeparation(rawDirection);

        _obstacleCheckRemaining -= deltaTime;
        if (!_usingDetour && _obstacleCheckRemaining <= 0f)
        {
            _obstacleCheckRemaining = 0.20f;
            if (IsBlocked(direction, Mathf.Min(horizontal.magnitude, 1.25f)))
            {
                if (TryFindDetourDirection(rawDirection, out Vector3 detourDir))
                {
                    _usingDetour = true;
                    _detourTimer = 0.9f;
                    _detourWaypoint = transform.position + detourDir * 1.4f;
                    currentWaypoint = _detourWaypoint;
                    direction = detourDir;
                }
                else
                {
                    HandleStuckOrInvalidPath();
                    return false;
                }
            }
        }

        Vector3 next = Vector3.MoveTowards(transform.position, transform.position + direction * horizontal.magnitude, _speed * deltaTime);
        bool nextValid = TryValidateGroundStep(next, out RaycastHit groundHit);
        if (!nextValid && direction != rawDirection)
        {
            // Never allow lateral creature separation to push a creature off valid terrain/NavMesh.
            Vector3 unseparatedNext = Vector3.MoveTowards(transform.position, transform.position + rawDirection * horizontal.magnitude, _speed * deltaTime);
            if (TryValidateGroundStep(unseparatedNext, out RaycastHit rawHit))
            {
                next = unseparatedNext;
                groundHit = rawHit;
                direction = rawDirection;
                nextValid = true;
            }
        }

        if (!nextValid)
        {
            if (!_usingDetour && TryFindDetourDirection(rawDirection, out Vector3 detourDir))
            {
                _usingDetour = true;
                _detourTimer = 0.9f;
                _detourWaypoint = transform.position + detourDir * 1.4f;
                return false;
            }

            HandleStuckOrInvalidPath();
            return false;
        }

        next.y = Mathf.MoveTowards(transform.position.y, groundHit.point.y + _groundOffset, 4f * deltaTime);
        transform.position = next;
        FaceDirection(direction, deltaTime, 360f);

        _progressCheckTimer -= deltaTime;
        if (_progressCheckTimer <= 0f)
        {
            _progressCheckTimer = 1.4f;
            float progressed = Vector2.Distance(new Vector2(transform.position.x, transform.position.z),
                new Vector2(_lastProgressPos.x, _lastProgressPos.z));
            _lastProgressPos = transform.position;
            if (progressed < 0.24f)
            {
                HandleStuckOrInvalidPath();
                return false;
            }
        }

        Vector2 finalDelta = new Vector2(_target.x - transform.position.x, _target.z - transform.position.z);
        if (finalDelta.sqrMagnitude < 0.12f && (_pathCorners == null || _pathCornerIndex >= _pathCorners.Length - 1))
        {
            _hasTarget = false;
            _idleRemaining = Random.Range(0.4f, 2.4f);
        }

        return true;
    }

    private bool TryValidateGroundStep(Vector3 next, out RaycastHit groundHit)
    {
        if (!TryGetGround(next, out groundHit))
            return false;

        return groundHit.normal.y >= 0.78f &&
               !IsPointUnderOverheadSolid(groundHit.point) &&
               !IsSolidObstacleAt(next, _bodyRadius + 0.14f, true) &&
               (!_pathUsesNavMesh || NavMesh.SamplePosition(next, out _, 1.4f, WalkableAreaMask));
    }

    private void InvalidateCurrentPath(bool recordFailedTarget)
    {
        if (recordFailedTarget && _hasTarget)
            RecordFailedTarget(_target);

        _hasTarget = false;
        _pathUsesNavMesh = false;
        _usingDetour = false;
        _pathCorners = null;
        _pathCornerIndex = 0;
        _navPath?.ClearCorners();
    }

    private void HandleStuckOrInvalidPath()
    {
        InvalidateCurrentPath(true);
        if (ChooseGroundTarget())
            _idleRemaining = 0.05f;
        else
            _idleRemaining = Random.Range(0.25f, 0.65f);
    }

    private void RecordFailedTarget(Vector3 failedPos)
    {
        float now = Time.time;
        for (int i = _recentFailedTargets.Count - 1; i >= 0; i--)
        {
            if (_recentFailedTargets[i].expiresAt <= now)
                _recentFailedTargets.RemoveAt(i);
        }
        if (_recentFailedTargets.Count >= 8)
            _recentFailedTargets.RemoveAt(0);
        _recentFailedTargets.Add(new FailedTarget
        {
            xz = new Vector2(failedPos.x, failedPos.z),
            expiresAt = now + 18f
        });
    }

    private bool IsRecentlyFailedTarget(Vector3 candidate)
    {
        float now = Time.time;
        Vector2 p = new Vector2(candidate.x, candidate.z);
        for (int i = 0; i < _recentFailedTargets.Count; i++)
        {
            FailedTarget f = _recentFailedTargets[i];
            if (f.expiresAt > now && (p - f.xz).sqrMagnitude < 42.25f) // 6.5m exclusion
                return true;
        }
        return false;
    }

    private Vector3 ApplyCreatureSeparation(Vector3 desiredDir)
    {
        Vector2 steer = Vector2.zero;
        Vector2 myPos = new Vector2(transform.position.x, transform.position.z);
        for (int i = 0; i < ActiveCreatures.Count; i++)
        {
            CreationLevel2CreatureLife other = ActiveCreatures[i];
            if (other == null || other == this || !IsGroundCreature(other._kind))
                continue;

            Vector2 delta = myPos - new Vector2(other.transform.position.x, other.transform.position.z);
            float minDist = _bodyRadius + other._bodyRadius + 0.45f;
            float distSq = delta.sqrMagnitude;
            if (distSq > 0.0001f && distSq < minDist * minDist)
            {
                float dist = Mathf.Sqrt(distSq);
                steer += (delta / dist) * ((minDist - dist) / minDist);
            }
        }

        if (steer.sqrMagnitude < 0.001f)
            return desiredDir;

        Vector3 combined = desiredDir + new Vector3(steer.x, 0f, steer.y) * 0.85f;
        combined.y = 0f;
        return combined.sqrMagnitude > 0.001f ? combined.normalized : desiredDir;
    }

    private bool IsInsideSolidOrOffMesh(out Vector3 escapeDir)
    {
        escapeDir = Vector3.zero;
        bool insideSolid = IsSolidObstacleAt(transform.position, _bodyRadius + 0.05f, true) ||
            (TryGetTerrainSurface(transform.position, out RaycastHit tHit) && IsPointUnderOverheadSolid(tHit.point));

        if (!insideSolid && (!_navMeshBuilt || NavMesh.SamplePosition(transform.position, out _, 1.0f, WalkableAreaMask)))
            return false;

        if (_navMeshBuilt && NavMesh.SamplePosition(transform.position, out NavMeshHit rescueHit, 12f, WalkableAreaMask))
        {
            Vector3 toMesh = rescueHit.position - transform.position;
            toMesh.y = 0f;
            if (toMesh.sqrMagnitude > 0.01f)
            {
                escapeDir = toMesh.normalized;
                return true;
            }
        }

        if (TryFindClearGroundNear(transform.position, out Vector3 clearPos))
        {
            Vector3 toClear = clearPos - transform.position;
            toClear.y = 0f;
            if (toClear.sqrMagnitude > 0.01f)
            {
                escapeDir = toClear.normalized;
                return true;
            }
        }
        return false;
    }

    private bool TryFindDetourDirection(Vector3 forward, out Vector3 detourDir)
    {
        float[] angles = { 35f, -35f, 65f, -65f, 100f, -100f, 140f, -140f };
        for (int i = 0; i < angles.Length; i++)
        {
            Vector3 rotated = Quaternion.AngleAxis(angles[i], Vector3.up) * forward;
            rotated.y = 0f;
            rotated.Normalize();
            Vector3 step = transform.position + rotated * 1.1f;
            if (!IsBlocked(rotated, 1.1f) && !IsSolidObstacleAt(step, _bodyRadius + 0.14f, true) &&
                TryGetGround(step, out RaycastHit hit) && hit.normal.y >= 0.78f &&
                !IsPointUnderOverheadSolid(hit.point) &&
                (!_navMeshBuilt || NavMesh.SamplePosition(step, out _, 1.15f, WalkableAreaMask)))
            {
                detourDir = rotated;
                return true;
            }
        }
        detourDir = forward;
        return false;
    }

    private bool ChooseGroundTarget()
    {
        NavMeshHit startNavHit = default;
        bool hasNavStart = _navMeshBuilt && NavMesh.SamplePosition(transform.position, out startNavHit, 6.0f, WalkableAreaMask);

        for (int attempt = 0; attempt < 28; attempt++)
        {
            bool relaxConstraints = attempt >= 16;
            Vector3 candidate;

            if (SharedWalkablePoints.Count > 0 && attempt % 4 != 3)
            {
                Vector3 anchor = SharedWalkablePoints[Random.Range(0, SharedWalkablePoints.Count)];
                if (attempt < 18)
                {
                    float maxSpan = Mathf.Max(28f, _roamRadius * 1.4f);
                    if ((anchor - transform.position).sqrMagnitude > maxSpan * maxSpan)
                        continue;
                }
                Vector2 jitter = Random.insideUnitCircle * 3.8f;
                candidate = new Vector3(anchor.x + jitter.x, anchor.y, anchor.z + jitter.y);
            }
            else
            {
                float r = Random.Range(4.0f, _roamRadius);
                float ang = Random.Range(0f, Mathf.PI * 2f);
                Vector3 origin = SharedWalkablePoints.Count > 0 ? transform.position : _roamCenter;
                candidate = origin + new Vector3(Mathf.Cos(ang) * r, 0f, Mathf.Sin(ang) * r);
            }

            if (IsRecentlyFailedTarget(candidate))
                continue;

            if (!relaxConstraints)
            {
                float distFromSelf = Vector2.Distance(new Vector2(candidate.x, candidate.z), new Vector2(transform.position.x, transform.position.z));
                if (distFromSelf < 4.0f)
                    continue;
            }

            if (!TryGetGround(candidate, out RaycastHit hit) || hit.normal.y < 0.78f || IsPointUnderOverheadSolid(hit.point))
                continue;

            candidate.y = hit.point.y + _groundOffset;
            if (!IsPositionAvailable(candidate, false))
                continue;

            if (!relaxConstraints && IsTargetOvercrowded(candidate))
                continue;

            if (_navMeshBuilt)
            {
                if (!hasNavStart || _navPath == null ||
                    !NavMesh.SamplePosition(candidate, out NavMeshHit endNavHit, 3.5f, WalkableAreaMask) ||
                    !NavMesh.CalculatePath(startNavHit.position, endNavHit.position, WalkableAreaMask, _navPath) ||
                    _navPath.status == NavMeshPathStatus.PathInvalid ||
                    _navPath.corners == null || _navPath.corners.Length < 2)
                {
                    continue;
                }

                Vector3 finalEnd = _navPath.corners[_navPath.corners.Length - 1];
                if (_navPath.status == NavMeshPathStatus.PathPartial &&
                    Vector2.Distance(new Vector2(finalEnd.x, finalEnd.z), new Vector2(transform.position.x, transform.position.z)) < 2.0f)
                {
                    continue;
                }

                if (IsRecentlyFailedTarget(finalEnd) || (!relaxConstraints && IsTargetOvercrowded(finalEnd)) ||
                    !IsNavPathClearOfObstacles(_navPath.corners))
                {
                    continue;
                }

                _pathCorners = _navPath.corners;
                _pathCornerIndex = 1;
                _target = finalEnd;
                _lastProgressPos = transform.position;
                _progressCheckTimer = 1.4f;
                _usingDetour = false;
                _pathUsesNavMesh = true;
                _hasTarget = true;
                return true;
            }

            Vector3 direction = candidate - transform.position;
            direction.y = 0f;
            if (direction.sqrMagnitude < 1.0f || direction.sqrMagnitude > 225f || IsBlocked(direction.normalized, direction.magnitude))
                continue;

            _pathCorners = new[] { transform.position, candidate };
            _pathCornerIndex = 1;
            _target = candidate;
            _lastProgressPos = transform.position;
            _progressCheckTimer = 1.4f;
            _usingDetour = false;
            _pathUsesNavMesh = false;
            _hasTarget = true;
            return true;
        }

        return TryChooseDirectGroundTarget() || TryChooseShortGroundTarget();
    }

    private bool TryChooseShortGroundTarget()
    {
        // Compact land pockets bounded by the river cannot always support the
        // long 3.5–12m fallback. Use a short, terrain-checked walk before giving up.
        for (int attempt = 0; attempt < 40; attempt++)
        {
            bool relaxSpacing = attempt >= 20;
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float distance = Random.Range(1.25f, 5.25f);
            Vector3 candidate = transform.position +
                new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);

            Vector2 fromRoam = new Vector2(candidate.x - _roamCenter.x, candidate.z - _roamCenter.z);
            float habitatLimit = _roamRadius * 1.25f;
            if (fromRoam.sqrMagnitude > habitatLimit * habitatLimit ||
                IsRecentlyFailedTarget(candidate) ||
                !TryGetGround(candidate, out RaycastHit hit) ||
                hit.normal.y < 0.78f ||
                IsPointUnderOverheadSolid(hit.point))
                continue;

            candidate.y = hit.point.y + _groundOffset;
            if (IsWaterHazard(candidate, _bodyRadius + 0.22f) || IsSolidObstacleAt(candidate, _bodyRadius + 0.22f, true))
                continue;

            Vector3 route = candidate - transform.position;
            route.y = 0f;
            if (route.sqrMagnitude < 0.64f ||
                IsBlocked(route.normalized, route.magnitude) ||
                CrossesSolidObstaclePath(transform.position, candidate, true) ||
                CrossesWaterPath(transform.position, candidate, _bodyRadius + 0.14f))
                continue;

            if (!relaxSpacing && HasCompetingDestination(candidate, 1.0f))
                continue;

            _pathCorners = new[] { transform.position, candidate };
            _pathCornerIndex = 1;
            _target = candidate;
            _lastProgressPos = transform.position;
            _progressCheckTimer = 1.4f;
            _usingDetour = false;
            _pathUsesNavMesh = false;
            _hasTarget = true;
            return true;
        }

        return false;
    }

    private bool HasCompetingDestination(Vector3 candidate, float minimumDistance)
    {
        float minimumDistanceSquared = minimumDistance * minimumDistance;
        Vector2 candidateXZ = new Vector2(candidate.x, candidate.z);
        for (int i = 0; i < ActiveCreatures.Count; i++)
        {
            CreationLevel2CreatureLife other = ActiveCreatures[i];
            if (other == null || other == this || !other._hasTarget)
                continue;

            Vector2 otherTarget = new Vector2(other._target.x, other._target.z);
            if ((candidateXZ - otherTarget).sqrMagnitude < minimumDistanceSquared)
                return true;
        }

        return false;
    }

#if UNITY_EDITOR
    private void LogRuntimeDiagnostic(string phase)
    {
        if (!_diagnosticRepresentative || !IsGroundCreature(_kind))
            return;

        bool hasNavMeshSample = NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 1.5f, WalkableAreaMask);
        bool hasCompletePath = false;
        string pathStatus = _navPath != null ? _navPath.status.ToString() : "no-path-object";
        if (_navMeshBuilt && hasNavMeshSample && _navPath != null && _hasTarget &&
            NavMesh.SamplePosition(_target, out NavMeshHit targetHit, 2.0f, WalkableAreaMask))
        {
            hasCompletePath = NavMesh.CalculatePath(navHit.position, targetHit.position, WalkableAreaMask, _navPath) &&
                              _navPath.status == NavMeshPathStatus.PathComplete;
            pathStatus = _navPath.status.ToString();
        }

        Rigidbody body = GetComponent<Rigidbody>();
        Animator animator = GetComponentInChildren<Animator>(true);
        NavMeshAgent agent = GetComponent<NavMeshAgent>();
        Vector3 positionDelta = _hasDiagnosticPreviousPosition
            ? transform.position - _diagnosticPreviousPosition
            : Vector3.zero;
        _diagnosticPreviousPosition = transform.position;
        _hasDiagnosticPreviousPosition = true;

        Debug.Log(
            $"[L2AnimalRuntime] phase={phase} name='{name}' kind={_kind} scriptEnabled={enabled} " +
            $"pos={transform.position} delta={positionDelta} changed={positionDelta.sqrMagnitude > 0.0001f} " +
            $"hasTarget={_hasTarget} destination={(_hasTarget ? _target.ToString() : "none")} " +
            $"idle={_idleRemaining:F2}s speed={_speed:F2} navMeshBuilt={_navMeshBuilt} " +
            $"samplePosition={hasNavMeshSample} pathStatus={pathStatus} completePath={hasCompletePath} " +
            $"agent={(agent != null ? $"present/enabled:{agent.enabled}" : "none")} " +
            $"rigidbody={(body != null ? $"present/kinematic:{body.isKinematic}/constraints:{body.constraints}" : "none")} " +
            $"animator={(animator != null ? $"present/rootMotion:{animator.applyRootMotion}" : "none")}",
            this);
    }
#endif

    private bool TryChooseDirectGroundTarget()
    {
        float maxDistance = Mathf.Min(12f, Mathf.Max(5f, _roamRadius));
        for (int attempt = 0; attempt < 16; attempt++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float distance = Random.Range(Mathf.Min(3.5f, maxDistance * 0.5f), maxDistance);
            Vector3 candidate = transform.position + new Vector3(Mathf.Cos(angle) * distance, 0f, Mathf.Sin(angle) * distance);

            Vector2 fromRoam = new Vector2(candidate.x - _roamCenter.x, candidate.z - _roamCenter.z);
            float habitatLimit = _roamRadius * 1.25f;
            if (fromRoam.sqrMagnitude > habitatLimit * habitatLimit)
                continue;
            if (IsRecentlyFailedTarget(candidate) || !TryGetGround(candidate, out RaycastHit hit) ||
                hit.normal.y < 0.78f || IsPointUnderOverheadSolid(hit.point))
                continue;

            candidate.y = hit.point.y + _groundOffset;
            if (!IsPositionAvailable(candidate, false) || IsTargetOvercrowded(candidate))
                continue;

            Vector3 route = candidate - transform.position;
            route.y = 0f;
            if (route.sqrMagnitude < 6.25f || IsBlocked(route.normalized, route.magnitude) ||
                CrossesSolidObstaclePath(transform.position, candidate, true) ||
                CrossesWaterPath(transform.position, candidate, _bodyRadius + 0.14f))
                continue;

            _pathCorners = new[] { transform.position, candidate };
            _pathCornerIndex = 1;
            _target = candidate;
            _lastProgressPos = transform.position;
            _progressCheckTimer = 1.4f;
            _usingDetour = false;
            _pathUsesNavMesh = false;
            _hasTarget = true;
            return true;
        }

        return false;
    }

    private bool IsNavPathClearOfObstacles(Vector3[] corners)
    {
        for (int i = 0; i < corners.Length - 1; i++)
        {
            if (CrossesSolidObstaclePath(corners[i], corners[i + 1], true) ||
                CrossesWaterPath(corners[i], corners[i + 1], _bodyRadius + 0.14f))
                return false;
        }
        return true;
    }

    private bool IsTargetOvercrowded(Vector3 candidate)
    {
        Vector2 c = new Vector2(candidate.x, candidate.z);
        int nearbyBodies = 0;
        for (int i = 0; i < ActiveCreatures.Count; i++)
        {
            CreationLevel2CreatureLife other = ActiveCreatures[i];
            if (other == null || other == this || !IsGroundCreature(other._kind))
                continue;

            if (other._hasTarget)
            {
                Vector2 ot = new Vector2(other._target.x, other._target.z);
                if ((c - ot).sqrMagnitude < 6.25f) // 2.5m destination spacing
                    return true;
            }

            Vector2 op = new Vector2(other.transform.position.x, other.transform.position.z);
            if ((c - op).sqrMagnitude < 16.0f) // 4.0m crowd check
            {
                nearbyBodies++;
                if (nearbyBodies >= 2)
                    return true;
            }
        }
        return false;
    }

    private bool UpdateSwimming(float deltaTime)
    {
        if (!_hasTarget && !ChooseSwimTarget(deltaTime))
            return false;

        Vector3 toTarget = _target - transform.position;
        Vector3 flatToTarget = new Vector3(toTarget.x, 0f, toTarget.z);
        if (flatToTarget.sqrMagnitude < 0.12f)
        {
            _hasTarget = false;
            _idleRemaining = Random.Range(0.10f, 0.45f);
            return true;
        }

        Vector3 direction = toTarget.normalized;
        float rx = Mathf.Max(0.35f, _fishHalfBounds.x);
        float rz = Mathf.Max(0.35f, _fishHalfBounds.z);
        float nx = (transform.position.x - _fishBoundsCenter.x) / rx;
        float nz = (transform.position.z - _fishBoundsCenter.z) / rz;
        float normSq = nx * nx + nz * nz;
        if (normSq > 0.72f)
        {
            // Steer smoothly back toward the open interior before touching the pond edge.
            Vector3 inward = new Vector3(_fishBoundsCenter.x - transform.position.x, 0f, _fishBoundsCenter.z - transform.position.z).normalized;
            float edgeWeight = Mathf.InverseLerp(0.72f, 0.98f, normSq);
            direction = Vector3.Slerp(direction, inward, Mathf.Clamp01(edgeWeight + 0.25f)).normalized;
            if (normSq > 0.90f)
            {
                _hasTarget = false;
                _idleRemaining = 0.05f;
            }
        }

        // Gentle fish-to-fish spacing so multiple fish spread naturally across the pond.
        for (int i = 0; i < ActiveCreatures.Count; i++)
        {
            CreationLevel2CreatureLife other = ActiveCreatures[i];
            if (other == null || other == this || other._kind != CreationCreatureKind.Fish)
                continue;
            Vector3 away = transform.position - other.transform.position;
            away.y = 0f;
            if (away.sqrMagnitude > 0.0001f && away.sqrMagnitude < 0.72f)
                direction = (direction + away.normalized * 0.6f).normalized;
        }

        Vector3 next = transform.position + direction * (_speed * deltaTime);
        next = ClampToPondEllipse(next);
        next.y = Mathf.Clamp(next.y, _fishMinY, _fishMaxY);
        transform.position = next;

        Vector3 flatDir = new Vector3(direction.x, 0f, direction.z);
        if (flatDir.sqrMagnitude > 0.0001f)
            FaceDirection(flatDir.normalized, deltaTime, 220f);
        return true;
    }

    private bool ChooseSwimTarget(float deltaTime)
    {
        if (_idleRemaining > 0f)
        {
            _idleRemaining -= deltaTime;
            return false;
        }

        float minSwimSpan = Mathf.Min(2.4f, Mathf.Min(_fishHalfBounds.x, _fishHalfBounds.z) * 0.65f);
        for (int attempt = 0; attempt < 12; attempt++)
        {
            float angle = Random.Range(0f, Mathf.PI * 2f);
            float radial = Mathf.Sqrt(Random.Range(0.06f, 0.82f));
            Vector3 candidate = new Vector3(
                _fishBoundsCenter.x + Mathf.Cos(angle) * _fishHalfBounds.x * radial,
                Random.Range(_fishMinY, _fishMaxY),
                _fishBoundsCenter.z + Mathf.Sin(angle) * _fishHalfBounds.z * radial);

            float flatDist = Vector2.Distance(new Vector2(candidate.x, candidate.z),
                new Vector2(transform.position.x, transform.position.z));
            if (attempt < 9 && flatDist < minSwimSpan)
                continue;

            _target = candidate;
            _hasTarget = true;
            return true;
        }

        _target = new Vector3(_fishBoundsCenter.x, (_fishMinY + _fishMaxY) * 0.5f, _fishBoundsCenter.z);
        _hasTarget = true;
        return true;
    }

    private Vector3 ClampToPondEllipse(Vector3 position)
    {
        float rx = Mathf.Max(0.25f, _fishHalfBounds.x);
        float rz = Mathf.Max(0.25f, _fishHalfBounds.z);
        float nx = (position.x - _fishBoundsCenter.x) / rx;
        float nz = (position.z - _fishBoundsCenter.z) / rz;
        float normSq = nx * nx + nz * nz;
        if (normSq > 1f)
        {
            float inv = 1f / Mathf.Sqrt(normSq);
            position.x = _fishBoundsCenter.x + nx * inv * rx;
            position.z = _fishBoundsCenter.z + nz * inv * rz;
        }

        return position;
    }

    private void CollectEnvironmentObstacles()
    {
        int sceneHandle = gameObject.scene.handle;
        if (_obstacleCacheBuilt && _obstacleCacheSceneHandle == sceneHandle)
            return;

        SharedSolidObstacles.Clear();
        _obstacleCacheSceneHandle = sceneHandle;
        _obstacleCacheBuilt = true;

        GameObject landscapeObject = GameObject.Find("Open Creation Landscape");
        if (landscapeObject != null)
        {
            Transform landscape = landscapeObject.transform;
            for (int i = 0; i < landscape.childCount; i++)
            {
                Transform child = landscape.GetChild(i);
                string childName = child.name;
                if (childName.StartsWith("Meadow Grove Pine ", System.StringComparison.Ordinal))
                {
                    float scale = Mathf.Max(0.5f, child.lossyScale.x);
                    AddSolidObstacle(child.position, scale * 1.15f, child.position.y - 0.5f, child.position.y + scale * 3.6f);
                }
                else if (IsMountainOrSceneryName(childName))
                {
                    Renderer[] childRenderers = child.GetComponentsInChildren<Renderer>(true);
                    Bounds combined = default;
                    bool hasBounds = false;
                    for (int rIdx = 0; rIdx < childRenderers.Length; rIdx++)
                    {
                        Renderer rend = childRenderers[rIdx];
                        if (rend == null) continue;
                        if (!hasBounds)
                        {
                            combined = rend.bounds;
                            hasBounds = true;
                        }
                        else
                        {
                            combined.Encapsulate(rend.bounds);
                        }
                    }

                    if (hasBounds)
                    {
                        // Cover the full mountain cone base cleanly so animals cannot enter the outer skirt.
                        float r = Mathf.Max(1.0f, Mathf.Max(combined.extents.x, combined.extents.z) * 1.04f);
                        AddSolidObstacle(new Vector3(combined.center.x, child.position.y, combined.center.z), r, combined.min.y, combined.max.y);
                    }
                    else
                    {
                        float r = Mathf.Max(1.2f, Mathf.Max(child.lossyScale.x, child.lossyScale.z) * 0.56f);
                        AddSolidObstacle(child.position, r, child.position.y - 1f, child.position.y + child.lossyScale.y);
                    }
                }
            }
        }

        // Collect solid scene structures (e.g., Houses, Buildings, Industries, Rocks)
        foreach (MeshRenderer mr in FindObjectsOfType<MeshRenderer>())
        {
            if (mr == null || !mr.gameObject.activeInHierarchy)
                continue;
            string n = mr.gameObject.name;
            if (n.Contains("Rock") || n.Contains("Boulder") || n.Contains("House") ||
                n.Contains("Building") || n.Contains("Industry") || n.Contains("Workshop") ||
                n.Contains("Factory") || n.Contains("StationHall") || n.Contains("StationRoof") ||
                n.Contains("TerminalBody") || n.Contains("ControlTower") || n.Contains("ControlCab"))
            {
                Bounds b = mr.bounds;
                float r = Mathf.Max(0.6f, Mathf.Max(b.extents.x, b.extents.z) * 0.9f);
                AddSolidObstacle(new Vector3(b.center.x, b.min.y, b.center.z), r, b.min.y, b.max.y);
            }
        }

        CreationLevel1WorldBuilder worldBuilder = FindObjectOfType<CreationLevel1WorldBuilder>();
        if (worldBuilder == null)
            return;

        Transform generatedRoot = worldBuilder.transform.Find("Generated Creation Elements");
        if (generatedRoot != null)
        {
            Transform mountainRoot = generatedRoot.Find("Created Mountain World Element");
            if (mountainRoot != null)
            {
                // Exact 5-cone footprint of CreationLevel1WorldBuilder.BuildMountainFormation
                Vector3[] mPos =
                {
                    new Vector3(-8.5f, 0f, 2f), new Vector3(-4.3f, 0f, 5f), new Vector3(0f, 0f, 1f),
                    new Vector3(4.4f, 0f, 4f), new Vector3(8f, 0f, 1.5f)
                };
                Vector3[] mScale =
                {
                    new Vector3(10f, 12f, 8f), new Vector3(13f, 17f, 10f), new Vector3(11f, 14f, 9f),
                    new Vector3(12f, 16f, 9f), new Vector3(9f, 11f, 7f)
                };
                for (int i = 0; i < mPos.Length; i++)
                {
                    Vector3 wp = mountainRoot.TransformPoint(mPos[i]);
                    float r = Mathf.Max(mScale[i].x, mScale[i].z) * 0.57f;
                    AddSolidObstacle(wp, r, wp.y - 1f, wp.y + mScale[i].y);
                }
            }
        }

        CreationLevel1WorldState worldState = JsonUtility.FromJson<CreationLevel1WorldState>(worldBuilder.CaptureWorldStateJson());
        if (worldState == null || worldState.elements == null)
            return;

        CreationLevel1WorldElementState forestState = null;
        for (int i = 0; i < worldState.elements.Count; i++)
        {
            if (worldState.elements[i] != null && worldState.elements[i].kind == CreationPieceKind.Forest)
            {
                forestState = worldState.elements[i];
                break;
            }
        }

        Transform forestRoot = generatedRoot != null ? generatedRoot.Find("Created Forest World Element") : null;
        if (forestState == null || forestRoot == null)
            return;

        Vector2[] groveCenters = { new Vector2(-6.5f, 3f), new Vector2(6.5f, 8f) };
        System.Random random = new System.Random(forestState.randomSeed);
        for (int grove = 0; grove < groveCenters.Length; grove++)
        {
            for (int i = 0; i < 9; i++)
            {
                float angle = (float)random.NextDouble() * Mathf.PI * 2f;
                float radius = Mathf.Sqrt((float)random.NextDouble()) * 5f;
                float treeScale = Mathf.Lerp(0.78f, 1.28f, (float)random.NextDouble());
                random.NextDouble();
                random.NextDouble();

                Vector3 localPosition = new Vector3(
                    groveCenters[grove].x + Mathf.Cos(angle) * radius,
                    0f,
                    groveCenters[grove].y + Mathf.Sin(angle) * radius);
                Vector3 wp = forestRoot.TransformPoint(localPosition);
                AddSolidObstacle(wp, treeScale * 1.15f, wp.y - 0.5f, wp.y + treeScale * 3.6f);
            }
        }
    }

    private static bool IsMountainOrSceneryName(string name)
    {
        return name.Contains("Peak") || name.Contains("Mountain") || name.Contains("Rock") ||
               name.Contains("Hill") || name.Contains("Cliff") || name.Contains("Boulder");
    }

    private void EnsureRuntimeNavMesh()
    {
        int sceneHandle = gameObject.scene.handle;
        if (_navMeshBuildAttempted && _navMeshSceneHandle == sceneHandle)
            return;

        if (_runtimeNavMeshInstance.valid)
            NavMesh.RemoveNavMeshData(_runtimeNavMeshInstance);
        _runtimeNavMeshInstance = default;
        if (_runtimeNavMeshData != null)
        {
            Destroy(_runtimeNavMeshData);
            _runtimeNavMeshData = null;
        }

        _navMeshSceneHandle = sceneHandle;
        _navMeshBuildAttempted = true;
        _navMeshBuilt = false;
        SharedWalkablePoints.Clear();

        List<NavMeshBuildSource> sources = new List<NavMeshBuildSource>();
        MeshFilter terrainFilter = _terrain != null ? _terrain.GetComponent<MeshFilter>() : null;
        Mesh sampledNavMeshTerrain = null;
        if (terrainFilter != null && terrainFilter.sharedMesh != null && terrainFilter.sharedMesh.isReadable)
        {
            sources.Add(new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Mesh,
                sourceObject = terrainFilter.sharedMesh,
                transform = terrainFilter.transform.localToWorldMatrix,
                area = 0
            });
        }
        else if (_terrain != null)
        {
            sampledNavMeshTerrain = BuildReadableTerrainNavMeshSource(_terrain);
            if (sampledNavMeshTerrain != null)
            {
                sources.Add(new NavMeshBuildSource
                {
                    shape = NavMeshBuildSourceShape.Mesh,
                    sourceObject = sampledNavMeshTerrain,
                    transform = Matrix4x4.identity,
                    area = 0
                });
            }
        }
        else
        {
            return;
        }

        for (int i = 0; i < SharedSolidObstacles.Count; i++)
        {
            SolidObstacle obs = SharedSolidObstacles[i];
            float sizeXZ = Mathf.Max(0.8f, obs.radius * 2f);
            float height = Mathf.Max(6f, obs.maxY - obs.minY + 2f);
            float centerY = (obs.minY + obs.maxY) * 0.5f;
            sources.Add(new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                size = new Vector3(sizeXZ, height, sizeXZ),
                transform = Matrix4x4.TRS(new Vector3(obs.center.x, centerY, obs.center.z), Quaternion.identity, Vector3.one),
                area = 1 // NotWalkable
            });
        }

        if (_hasPondBounds)
        {
            sources.Add(new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                size = new Vector3((_pondRadiiXZ.x + 0.55f) * 2f, 4f, (_pondRadiiXZ.y + 0.55f) * 2f),
                transform = Matrix4x4.TRS(new Vector3(_pondCenterXZ.x, 0f, _pondCenterXZ.y), Quaternion.identity, Vector3.one),
                area = 1
            });
        }

        // Carve river triangles into the NavMesh as NotWalkable so pathfinding routes around river water too.
        int riverStep = Mathf.Max(1, SharedRiverTriangles.Count / 36);
        for (int i = 0; i < SharedRiverTriangles.Count; i += riverStep)
        {
            WaterTriangle2D tri = SharedRiverTriangles[i];
            float cx = (tri.minX + tri.maxX) * 0.5f;
            float cz = (tri.minZ + tri.maxZ) * 0.5f;
            float sx = Mathf.Max(1.2f, tri.maxX - tri.minX + 0.7f);
            float sz = Mathf.Max(1.2f, tri.maxZ - tri.minZ + 0.7f);
            sources.Add(new NavMeshBuildSource
            {
                shape = NavMeshBuildSourceShape.Box,
                size = new Vector3(sx, 5f, sz),
                transform = Matrix4x4.TRS(new Vector3(cx, 0f, cz), Quaternion.identity, Vector3.one),
                area = 1
            });
        }

        NavMeshBuildSettings settings = NavMesh.GetSettingsByID(0);
        settings.agentRadius = 0.52f;
        settings.agentSlope = 22f;
        settings.agentClimb = 0.35f;
        settings.overrideVoxelSize = true;
        settings.voxelSize = 0.25f;
        settings.overrideTileSize = true;
        settings.tileSize = 64;

        Bounds buildBounds = _terrain.bounds;
        buildBounds.Expand(new Vector3(4f, 40f, 4f));
        _runtimeNavMeshData = NavMeshBuilder.BuildNavMeshData(settings, sources, buildBounds, Vector3.zero, Quaternion.identity);
        if (sampledNavMeshTerrain != null)
            Destroy(sampledNavMeshTerrain);
        if (_runtimeNavMeshData != null)
        {
            _runtimeNavMeshInstance = NavMesh.AddNavMeshData(_runtimeNavMeshData);
            _navMeshBuilt = _runtimeNavMeshInstance.valid;
            if (_navMeshBuilt)
                PopulateSharedWalkablePoints(_terrain);
            else
                Debug.LogWarning("[CreationLevel2Life] Runtime NavMesh could not be registered; using terrain-checked local wandering.", this);
        }
    }

    private void PopulateSharedWalkablePoints(MeshCollider terrain)
    {
        SharedWalkablePoints.Clear();
        if (terrain == null)
            return;

        Bounds b = terrain.bounds;
        float minX = b.min.x + 5f;
        float maxX = b.max.x - 5f;
        float minZ = b.min.z + 5f;
        float maxZ = b.max.z - 5f;
        const int steps = 28;
        for (int gz = 0; gz < steps; gz++)
        {
            float z = Mathf.Lerp(minZ, maxZ, (gz + 0.5f) / steps);
            for (int gx = 0; gx < steps; gx++)
            {
                float x = Mathf.Lerp(minX, maxX, (gx + 0.5f) / steps);
                Vector3 sample = new Vector3(x, b.max.y, z);
                if (!TryGetGround(sample, out RaycastHit groundHit) || groundHit.normal.y < 0.87f)
                    continue;
                if (IsSolidObstacleAt(groundHit.point, 0.85f, true) || IsWaterHazard(groundHit.point, 0.85f))
                    continue;
                if (NavMesh.SamplePosition(groundHit.point, out NavMeshHit navHit, 1.5f, WalkableAreaMask))
                    SharedWalkablePoints.Add(navHit.position);
            }
        }
    }

    private static Mesh BuildReadableTerrainNavMeshSource(MeshCollider terrain)
    {
        const int grid = 32;
        Bounds b = terrain.bounds;
        Vector3[] verts = new Vector3[(grid + 1) * (grid + 1)];
        int[] tris = new int[grid * grid * 6];
        for (int z = 0; z <= grid; z++)
        {
            float wz = Mathf.Lerp(b.min.z, b.max.z, z / (float)grid);
            for (int x = 0; x <= grid; x++)
            {
                float wx = Mathf.Lerp(b.min.x, b.max.x, x / (float)grid);
                float wy = b.min.y;
                if (terrain.Raycast(new Ray(new Vector3(wx, b.max.y + 40f, wz), Vector3.down), out RaycastHit hit, b.size.y + 80f))
                    wy = hit.point.y;
                verts[z * (grid + 1) + x] = new Vector3(wx, wy, wz);
            }
        }
        int ti = 0;
        for (int z = 0; z < grid; z++)
        {
            for (int x = 0; x < grid; x++)
            {
                int a = z * (grid + 1) + x;
                int c = a + (grid + 1);
                tris[ti++] = a; tris[ti++] = c; tris[ti++] = a + 1;
                tris[ti++] = a + 1; tris[ti++] = c; tris[ti++] = c + 1;
            }
        }
        Mesh mesh = new Mesh { name = "RuntimeReadableTerrainNavMesh" };
        mesh.vertices = verts;
        mesh.triangles = tris;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void CollectWaterHazards()
    {
        int sceneHandle = gameObject.scene.handle;
        if (_waterCacheBuilt && _waterCacheSceneHandle == sceneHandle)
            return;

        SharedRiverTriangles.Clear();
        _waterCacheSceneHandle = sceneHandle;
        _waterCacheBuilt = true;
        _loggedShallowPondNotice = false;

        if (_pondSurface != null)
        {
            Bounds pondBounds = _pondSurface.bounds;
            _pondCenterXZ = new Vector2(pondBounds.center.x, pondBounds.center.z);
            _pondRadiiXZ = new Vector2(
                Mathf.Max(0.25f, pondBounds.extents.x),
                Mathf.Max(0.25f, pondBounds.extents.z));
            _hasPondBounds = true;
        }
        else
        {
            _hasPondBounds = false;
        }

        AddRiverWaterMesh("Winding River Through the Meadow");
        AddRiverWaterMesh("Winding Created Water Feature");
    }

    private static void AddRiverWaterMesh(string objectName)
    {
        GameObject riverObject = GameObject.Find(objectName);
        if (riverObject == null)
            return;

        Transform riverTransform = riverObject.transform;
        MeshFilter filter = riverObject.GetComponent<MeshFilter>();
        Mesh mesh = filter != null ? filter.sharedMesh : null;
        if (mesh != null && mesh.isReadable)
        {
            Vector3[] vertices = mesh.vertices;
            int[] triangles = mesh.triangles;
            for (int i = 0; i + 2 < triangles.Length; i += 3)
            {
                Vector3 wa = riverTransform.TransformPoint(vertices[triangles[i]]);
                Vector3 wb = riverTransform.TransformPoint(vertices[triangles[i + 1]]);
                Vector3 wc = riverTransform.TransformPoint(vertices[triangles[i + 2]]);
                AddRiverTriangle(wa, wb, wc);
            }
            return;
        }

        // Static-batched scene meshes (e.g. OpenCreationRiver) are non-readable in Play Mode;
        // reconstruct the exact landscape river ribbon in 2D XZ so land creatures avoid it.
        if (objectName == "Winding River Through the Meadow")
            AddLandscapeRiverRibbon(riverTransform);
    }

    private static void AddLandscapeRiverRibbon(Transform riverTransform)
    {
        const int segments = 144;
        Vector2[] route =
        {
            new Vector2(0f, -30f), new Vector2(-12f, -17f), new Vector2(-24f, -3f),
            new Vector2(-26f, 10f), new Vector2(-12f, 22f), new Vector2(13f, 35f),
            new Vector2(25f, 49f), new Vector2(28f, 63f), new Vector2(14f, 77f),
            new Vector2(-12f, 91f), new Vector2(-20f, 105f)
        };

        Vector3 prevLeft = default;
        Vector3 prevRight = default;
        for (int i = 0; i <= segments; i++)
        {
            float t = i / (float)segments;
            Vector2 point = SampleCatmullRom(route, t);
            float halfWidth = 3.1f + 0.55f * Mathf.Sin(t * Mathf.PI * 4f) + 0.2f * Mathf.Sin(t * Mathf.PI * 9f);
            Vector3 left = riverTransform.TransformPoint(new Vector3(point.x - halfWidth, 0f, point.y));
            Vector3 right = riverTransform.TransformPoint(new Vector3(point.x + halfWidth, 0f, point.y));

            if (i > 0)
            {
                AddRiverTriangle(prevLeft, left, prevRight);
                AddRiverTriangle(prevRight, left, right);
            }

            prevLeft = left;
            prevRight = right;
        }
    }

    private static void AddRiverTriangle(Vector3 wa, Vector3 wb, Vector3 wc)
    {
        Vector2 a = new Vector2(wa.x, wa.z);
        Vector2 b = new Vector2(wb.x, wb.z);
        Vector2 c = new Vector2(wc.x, wc.z);
        SharedRiverTriangles.Add(new WaterTriangle2D
        {
            a = a,
            b = b,
            c = c,
            minX = Mathf.Min(a.x, Mathf.Min(b.x, c.x)),
            maxX = Mathf.Max(a.x, Mathf.Max(b.x, c.x)),
            minZ = Mathf.Min(a.y, Mathf.Min(b.y, c.y)),
            maxZ = Mathf.Max(a.y, Mathf.Max(b.y, c.y))
        });
    }

    private static Vector2 SampleCatmullRom(Vector2[] points, float t)
    {
        float scaled = Mathf.Clamp01(t) * (points.Length - 1);
        int segment = Mathf.Min(Mathf.FloorToInt(scaled), points.Length - 2);
        float u = scaled - segment;
        Vector2 p0 = points[Mathf.Max(0, segment - 1)];
        Vector2 p1 = points[segment];
        Vector2 p2 = points[segment + 1];
        Vector2 p3 = points[Mathf.Min(points.Length - 1, segment + 2)];
        return 0.5f * ((2f * p1) + (-p0 + p2) * u +
            (2f * p0 - 5f * p1 + 4f * p2 - p3) * (u * u) +
            (-p0 + 3f * p1 - 3f * p2 + p3) * (u * u * u));
    }

    private static bool IsWaterHazard(Vector3 worldPos, float clearance)
    {
        Vector2 p = new Vector2(worldPos.x, worldPos.z);

        if (_hasPondBounds)
        {
            float rx = _pondRadiiXZ.x + clearance;
            float rz = _pondRadiiXZ.y + clearance;
            float dx = (p.x - _pondCenterXZ.x) / rx;
            float dz = (p.y - _pondCenterXZ.y) / rz;
            if (dx * dx + dz * dz <= 1f)
                return true;
        }

        float clearanceSq = clearance * clearance;
        for (int i = 0; i < SharedRiverTriangles.Count; i++)
        {
            WaterTriangle2D tri = SharedRiverTriangles[i];
            if (p.x < tri.minX - clearance || p.x > tri.maxX + clearance ||
                p.y < tri.minZ - clearance || p.y > tri.maxZ + clearance)
                continue;

            if (PointToTriangleDistanceSqXZ(p, tri) <= clearanceSq)
                return true;
        }

        return false;
    }

    private static bool CrossesWaterPath(Vector3 start, Vector3 end, float clearance)
    {
        float distance = Vector2.Distance(new Vector2(start.x, start.z), new Vector2(end.x, end.z));
        int steps = Mathf.Clamp(Mathf.CeilToInt(distance / 0.45f), 2, 16);
        for (int i = 1; i <= steps; i++)
        {
            Vector3 sample = Vector3.Lerp(start, end, i / (float)steps);
            if (IsWaterHazard(sample, clearance))
                return true;
        }

        return false;
    }

    private static float PointToTriangleDistanceSqXZ(Vector2 p, WaterTriangle2D tri)
    {
        if (IsPointInTriangle2D(p, tri.a, tri.b, tri.c))
            return 0f;

        float d1 = PointToSegmentDistanceSq2D(p, tri.a, tri.b);
        float d2 = PointToSegmentDistanceSq2D(p, tri.b, tri.c);
        float d3 = PointToSegmentDistanceSq2D(p, tri.c, tri.a);
        return Mathf.Min(d1, Mathf.Min(d2, d3));
    }

    private static bool IsPointInTriangle2D(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        float d1 = Sign2D(p, a, b);
        float d2 = Sign2D(p, b, c);
        float d3 = Sign2D(p, c, a);
        bool hasNeg = d1 < 0f || d2 < 0f || d3 < 0f;
        bool hasPos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(hasNeg && hasPos);
    }

    private static float Sign2D(Vector2 p1, Vector2 p2, Vector2 p3)
    {
        return (p1.x - p3.x) * (p2.y - p3.y) - (p2.x - p3.x) * (p1.y - p3.y);
    }

    private static float PointToSegmentDistanceSq2D(Vector2 p, Vector2 a, Vector2 b)
    {
        Vector2 ab = b - a;
        float lengthSq = ab.sqrMagnitude;
        float t = lengthSq > 0.00001f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lengthSq) : 0f;
        Vector2 closest = a + ab * t;
        return (p - closest).sqrMagnitude;
    }

    private void AddSolidObstacle(Vector3 center, float radius, float minY, float maxY)
    {
        SharedSolidObstacles.Add(new SolidObstacle
        {
            center = center,
            radius = Mathf.Max(0.35f, radius),
            minY = minY,
            maxY = Mathf.Max(minY + 1f, maxY)
        });
    }

    private static bool IsSolidObstacleAt(Vector3 worldPos, float clearance, bool groundOnly)
    {
        Vector2 p = new Vector2(worldPos.x, worldPos.z);
        for (int i = 0; i < SharedSolidObstacles.Count; i++)
        {
            SolidObstacle obstacle = SharedSolidObstacles[i];
            if (!groundOnly && (worldPos.y < obstacle.minY - 0.5f || worldPos.y > obstacle.maxY + 0.5f))
                continue;

            float totalClearance = obstacle.radius + clearance;
            Vector2 delta = p - new Vector2(obstacle.center.x, obstacle.center.z);
            if (delta.sqrMagnitude < totalClearance * totalClearance)
                return true;
        }
        return false;
    }

    private bool CrossesSolidObstaclePath(Vector3 start, Vector3 end, bool groundOnly)
    {
        Vector2 a = new Vector2(start.x, start.z);
        Vector2 b = new Vector2(end.x, end.z);
        Vector2 segment = b - a;
        float lengthSquared = segment.sqrMagnitude;
        float midY = (start.y + end.y) * 0.5f;

        for (int i = 0; i < SharedSolidObstacles.Count; i++)
        {
            SolidObstacle obstacle = SharedSolidObstacles[i];
            if (!groundOnly && (midY < obstacle.minY - 0.5f || midY > obstacle.maxY + 0.5f))
                continue;

            Vector2 center = new Vector2(obstacle.center.x, obstacle.center.z);
            float clearance = obstacle.radius + _bodyRadius;
            float clearanceSq = clearance * clearance;
            if ((center - a).sqrMagnitude < clearanceSq && Vector2.Dot(center - a, segment) <= 0f)
                continue;

            float t = lengthSquared > 0.0001f ? Mathf.Clamp01(Vector2.Dot(center - a, segment) / lengthSquared) : 0f;
            Vector2 closest = a + segment * t;
            if ((center - closest).sqrMagnitude < clearanceSq)
                return true;
        }

        return false;
    }

    private bool TryGetTerrainSurface(Vector3 position, out RaycastHit hit)
    {
        hit = default;
        if (_terrain == null || _terrain.sharedMesh == null)
            return false;

        Bounds bounds = _terrain.bounds;
        if (position.x < bounds.min.x || position.x > bounds.max.x ||
            position.z < bounds.min.z || position.z > bounds.max.z)
            return false;

        Ray ray = new Ray(new Vector3(position.x, bounds.max.y + 50f, position.z), Vector3.down);
        return _terrain.Raycast(ray, out hit, bounds.size.y + 100f);
    }

    private bool TryGetGround(Vector3 position, out RaycastHit hit)
    {
        if (!TryGetTerrainSurface(position, out hit))
            return false;

        return !IsWaterHazard(hit.point, _bodyRadius + 0.18f) && !IsPointUnderOverheadSolid(hit.point);
    }

    private bool IsPointUnderOverheadSolid(Vector3 groundPoint)
    {
        int ignoreRaycastLayer = LayerMask.NameToLayer("Ignore Raycast");
        int mask = ignoreRaycastLayer >= 0 ? ~(1 << ignoreRaycastLayer) : ~0;
        Ray downward = new Ray(new Vector3(groundPoint.x, groundPoint.y + 45f, groundPoint.z), Vector3.down);
        RaycastHit[] hits = Physics.RaycastAll(downward, 46f, mask, QueryTriggerInteraction.Ignore);
        for (int i = 0; i < hits.Length; i++)
        {
            Collider col = hits[i].collider;
            if (col == null || col == _terrain || col.transform.IsChildOf(transform))
                continue;
            if (col.GetComponentInParent<CreationLevel2CreatureLife>() != null ||
                col.GetComponentInParent<CreationLevel2Token>() != null)
                continue;
            if (col.transform.name.Contains("Placement Plate") || col.transform.name.Contains("Pond"))
                continue;

            if (hits[i].point.y > groundPoint.y + 0.12f)
                return true;
        }
        return false;
    }

    private bool IsBlocked(Vector3 direction, float distance)
    {
        if (direction.sqrMagnitude < 0.001f || distance <= 0.05f)
            return false;

        Vector3 origin = transform.position + Vector3.up * Mathf.Max(0.35f, GetCombinedBounds().extents.y * 0.45f);
        float castDistance = Mathf.Min(distance, 1.1f);
        Vector3 end = transform.position + direction * castDistance;
        if (CrossesSolidObstaclePath(transform.position, end, true) || CrossesWaterPath(transform.position, end, _bodyRadius + 0.18f))
            return true;

        int ignoreRaycastLayer = LayerMask.NameToLayer("Ignore Raycast");
        int obstacleMask = ignoreRaycastLayer >= 0 ? ~(1 << ignoreRaycastLayer) : ~0;
        return Physics.SphereCast(origin, Mathf.Min(_bodyRadius * 0.6f, 0.45f),
            direction, out RaycastHit hit, castDistance, obstacleMask, QueryTriggerInteraction.Ignore) &&
            hit.collider != null && hit.collider != _terrain &&
            !hit.collider.transform.IsChildOf(transform);
    }

    private bool IsAirborneBlocked(Vector3 direction, float distance)
    {
        if (direction.sqrMagnitude < 0.001f || distance <= 0.05f)
            return false;

        Vector3 origin = transform.position;
        float castDistance = Mathf.Min(distance, 1.1f);
        Vector3 end = origin + direction * castDistance;
        if (CrossesSolidObstaclePath(origin, end, false))
            return true;

        int ignoreRaycastLayer = LayerMask.NameToLayer("Ignore Raycast");
        int obstacleMask = ignoreRaycastLayer >= 0 ? ~(1 << ignoreRaycastLayer) : ~0;
        return Physics.SphereCast(origin, Mathf.Min(_bodyRadius * 0.6f, 0.45f),
            direction, out RaycastHit hit, castDistance, obstacleMask, QueryTriggerInteraction.Ignore) &&
            hit.collider != null && hit.collider != _terrain &&
            !hit.collider.transform.IsChildOf(transform);
    }

    private void FaceDirection(Vector3 direction, float deltaTime, float degreesPerSecond)
    {
        if (direction.sqrMagnitude < 0.001f)
            return;

        Quaternion targetRotation = Quaternion.LookRotation(direction, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRotation, degreesPerSecond * deltaTime);
    }

    private void Animate(bool moving)
    {
        float freq = _kind == CreationCreatureKind.Fish ? 7.5f :
            _kind == CreationCreatureKind.Bird ? (_birdAirborne ? 11.5f : 2.2f) :
            _kind == CreationCreatureKind.Dog ? (moving ? 9.2f : 2.4f) :
            _kind == CreationCreatureKind.Cat ? (moving ? 8.5f : 2.0f) :
            _kind == CreationCreatureKind.Cow ? (moving ? 5.2f : 1.4f) :
            _kind == CreationCreatureKind.Goat ? (moving ? 7.6f : 1.8f) :
            (moving ? 7.2f : 1.8f);
        float phase = _clock * freq;

        float bob = _kind == CreationCreatureKind.Fish ? Mathf.Sin(phase) * 0.022f :
            (_kind == CreationCreatureKind.Bird && _birdAirborne) ? Mathf.Sin(phase) * 0.06f :
            Mathf.Abs(Mathf.Sin(phase)) * (moving ? 0.024f : 0.006f);

        if (_visualRoot != null && _visualRoot != transform)
        {
            _visualRoot.localPosition = _visualBasePosition + Vector3.up * bob;
            float swayY = _kind == CreationCreatureKind.Fish ? Mathf.Sin(phase) * 3.4f :
                moving ? Mathf.Sin(phase) * 1.4f : Mathf.Sin(phase * 0.4f) * 0.4f;
            float rollZ = _kind == CreationCreatureKind.Bird && _birdAirborne ? _birdBankAngle : 0f;
            _visualRoot.localRotation = _visualBaseRotation * Quaternion.Euler(0f, swayY, rollZ);
        }

        // Birds alternate active wing-flapping bursts with brief soaring glides
        bool birdGliding = _kind == CreationCreatureKind.Bird && _birdAirborne && Mathf.Sin(_clock * 0.85f) < -0.25f;

        for (int i = 0; i < _jointMotions.Count; i++)
        {
            JointMotion joint = _jointMotions[i];
            if (joint.transform == null)
                continue;

            float angle;
            if (joint.wingSign != 0f)
            {
                if (_birdAirborne)
                    angle = (birdGliding ? 60f + Mathf.Sin(_clock * 2.5f) * 5f : 56f + Mathf.Sin(phase) * 40f) * joint.wingSign;
                else
                    angle = 0f; // wings tucked neatly when perched
            }
            else if (joint.tailFreqMult > 0.1f)
            {
                float tailSpeed = moving ? freq * joint.tailFreqMult : 4.2f * joint.tailFreqMult;
                angle = Mathf.Sin(_clock * tailSpeed + joint.phaseOffset) * joint.amplitude * (moving ? 1.0f : 0.65f);
            }
            else if (joint.idleGrazeTilt > 0.01f)
            {
                // Grazing head-dip when Cow/Goat pauses, or subtle stride bob while walking
                float grazeCycle = Mathf.Max(0f, Mathf.Sin(_clock * 0.65f + joint.phaseOffset));
                angle = moving
                    ? Mathf.Sin(phase + joint.phaseOffset) * joint.amplitude
                    : grazeCycle * joint.idleGrazeTilt;
            }
            else if (_kind == CreationCreatureKind.Fish)
            {
                angle = Mathf.Sin(phase + joint.phaseOffset) * joint.amplitude;
            }
            else if (moving)
            {
                angle = Mathf.Sin(phase + joint.phaseOffset) * joint.amplitude;
            }
            else
            {
                angle = Mathf.Sin(_clock * 1.4f + joint.phaseOffset) * (joint.amplitude * 0.07f);
            }

            joint.transform.localRotation = joint.restRotation * Quaternion.AngleAxis(angle, joint.localAxis);
        }
    }

    private void ApplyNaturalColorVariation()
    {
        if (_renderers == null || _renderers.Length == 0)
            return;

        Color tint = Color.white;
        bool applyTint = false;
        int targetMaterialIndex = 0;

        if (_kind == CreationCreatureKind.Human)
        {
            Color[] jacketColors =
            {
                new Color(0.26f, 0.42f, 0.58f), // Denim Slate
                new Color(0.24f, 0.44f, 0.30f), // Alpine Pine
                new Color(0.62f, 0.43f, 0.22f), // Warm Ochre
                new Color(0.54f, 0.24f, 0.26f), // Burgundy Coat
                new Color(0.36f, 0.38f, 0.42f), // Charcoal Tweed
                new Color(0.45f, 0.52f, 0.34f)  // Olive Jacket
            };
            tint = jacketColors[Mathf.Abs(GetInstanceID()) % jacketColors.Length];
            // Jacket submesh is index 2 on L2_Human_LOD* when built, safely guarded by sharedMaterials length
            targetMaterialIndex = 2;
            applyTint = true;
        }
        else if (_kind == CreationCreatureKind.Dog)
        {
            Color[] coatTints = { new Color(1.00f, 0.94f, 0.86f), new Color(0.86f, 0.72f, 0.58f), new Color(0.66f, 0.58f, 0.50f), new Color(0.95f, 0.85f, 0.68f) };
            tint = coatTints[Mathf.Abs(GetInstanceID()) % coatTints.Length];
            applyTint = true;
        }
        else if (_kind == CreationCreatureKind.Goat)
        {
            Color[] goatTints = { Color.white, new Color(0.88f, 0.84f, 0.78f), new Color(0.76f, 0.72f, 0.68f) };
            tint = goatTints[Mathf.Abs(GetInstanceID()) % goatTints.Length];
            applyTint = true;
        }
        else if (_kind == CreationCreatureKind.Fish)
        {
            Color[] pondFishTints =
            {
                Color.white,                     // Golden Koi
                new Color(0.95f, 0.62f, 0.36f),  // Tangerine Carp
                new Color(0.72f, 0.78f, 0.74f),  // Silver-Olive Trout
                new Color(0.96f, 0.86f, 0.62f)   // Amber Perch
            };
            tint = pondFishTints[Mathf.Abs(GetInstanceID()) % pondFishTints.Length];
            applyTint = true;
        }

        if (!applyTint) return;
        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        mpb.SetColor("_BaseColor", tint);
        for (int i = 0; i < _renderers.Length; i++)
        {
            Renderer r = _renderers[i];
            if (r == null) continue;
            if (_kind == CreationCreatureKind.Human)
            {
                for (int mIdx = 0; mIdx < r.sharedMaterials.Length; mIdx++)
                {
                    if (r.sharedMaterials[mIdx] != null && r.sharedMaterials[mIdx].name.Contains("Jacket"))
                        r.SetPropertyBlock(mpb, mIdx);
                }
            }
            else if (targetMaterialIndex < r.sharedMaterials.Length)
            {
                r.SetPropertyBlock(mpb, targetMaterialIndex);
            }
        }
    }

    private void CacheProceduralJoints()
    {
        switch (_kind)
        {
            case CreationCreatureKind.Human:
                AddJoint("mixamorig:LeftUpLeg", Vector3.right, 22f, 0f);
                AddJoint("mixamorig:RightUpLeg", Vector3.right, 22f, Mathf.PI);
                AddJoint("mixamorig:LeftLeg", Vector3.right, 16f, Mathf.PI * 0.65f);
                AddJoint("mixamorig:RightLeg", Vector3.right, 16f, Mathf.PI * 1.65f);
                AddJoint("mixamorig:LeftArm", Vector3.right, 16f, Mathf.PI);
                AddJoint("mixamorig:RightArm", Vector3.right, 16f, 0f);
                AddJoint("mixamorig:LeftForeArm", Vector3.right, 10f, Mathf.PI + 0.5f);
                AddJoint("mixamorig:RightForeArm", Vector3.right, 10f, 0.5f);
                AddJoint("mixamorig:Spine", Vector3.up, 3.5f, 0f);
                AddJoint("mixamorig:Head", Vector3.up, 10f, 0.4f);
                break;

            case CreationCreatureKind.Dog:
            case CreationCreatureKind.Cat:
            case CreationCreatureKind.Cow:
            case CreationCreatureKind.Goat:
                float stride = _kind == CreationCreatureKind.Cow ? 16f : 22f;
                float knee = _kind == CreationCreatureKind.Cow ? 12f : 18f;
                float graze = (_kind == CreationCreatureKind.Cow || _kind == CreationCreatureKind.Goat) ? 24f : 8f;
                float tailWag = _kind == CreationCreatureKind.Dog ? 1.45f : 0.85f;

                AddJoint("FrontUpperLeg_L", Vector3.right, stride, 0f);
                AddJoint("FrontUpperLeg_R", Vector3.right, stride, Mathf.PI);
                AddJoint("BackUpperLeg_L", Vector3.right, stride, Mathf.PI);
                AddJoint("BackUpperLeg_R", Vector3.right, stride, 0f);
                AddJoint("FrontLowerLeg_L", Vector3.right, knee, 0.6f);
                AddJoint("FrontLowerLeg_R", Vector3.right, knee, Mathf.PI + 0.6f);
                AddJoint("BackLowerLeg_L", Vector3.right, knee, Mathf.PI + 0.6f);
                AddJoint("BackLowerLeg_R", Vector3.right, knee, 0.6f);
                AddJoint("Neck", Vector3.right, 4f, 0f, graze * 0.55f);
                AddJoint("Head", Vector3.right, 5f, 0.5f, graze * 0.45f);
                AddJoint("Tail_1", Vector3.up, _kind == CreationCreatureKind.Dog ? 26f : 14f, 0f, 0f, tailWag);
                AddJoint("Tail_2", Vector3.up, _kind == CreationCreatureKind.Dog ? 18f : 10f, 0.7f, 0f, tailWag);
                break;

            case CreationCreatureKind.Bird:
                AddJoint("Wing_L", Vector3.forward, 36f, 0f, 0f, 0f, -1f);
                AddJoint("Wing_R", Vector3.forward, 36f, 0f, 0f, 0f, 1f);
                AddJoint("Head", Vector3.up, 18f, 0.2f);
                AddJoint("Tail_1", Vector3.right, 8f, 0f);
                break;

            case CreationCreatureKind.Fish:
                AddJoint("Tail", Vector3.up, 26f, 0f);
                AddJoint("FinL", Vector3.forward, 16f, 0f);
                AddJoint("FinR", Vector3.forward, 16f, Mathf.PI);
                break;
        }
    }

    private void AddJoint(string name, Vector3 rootSpaceAxis, float amplitude, float phaseOffset,
        float idleGrazeTilt = 0f, float tailFreqMult = 0f, float wingSign = 0f)
    {
        Transform joint = FindDescendant(transform, name);
        if (joint == null)
            return;

        // Convert desired anatomical axis cleanly from creature root into the bone's local space
        Vector3 localAxis = joint.InverseTransformDirection(transform.TransformDirection(rootSpaceAxis));
        if (localAxis.sqrMagnitude < 1e-6f)
            localAxis = rootSpaceAxis;
        else
            localAxis.Normalize();

        _jointMotions.Add(new JointMotion
        {
            transform = joint,
            restRotation = joint.localRotation,
            localAxis = localAxis,
            amplitude = amplitude,
            phaseOffset = phaseOffset,
            idleGrazeTilt = idleGrazeTilt,
            tailFreqMult = tailFreqMult,
            wingSign = wingSign
        });
    }

    private static Transform FindDescendant(Transform parent, string targetName)
    {
        for (int i = 0; i < parent.childCount; i++)
        {
            Transform child = parent.GetChild(i);
            if (child.name == targetName)
                return child;

            Transform nested = FindDescendant(child, targetName);
            if (nested != null)
                return nested;
        }

        return null;
    }

    private static bool IsGroundCreature(CreationCreatureKind kind)
    {
        return kind == CreationCreatureKind.Human || kind == CreationCreatureKind.Dog ||
            kind == CreationCreatureKind.Cat || kind == CreationCreatureKind.Cow ||
            kind == CreationCreatureKind.Goat || kind == CreationCreatureKind.Bird;
    }
}
