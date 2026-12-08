using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

public enum CivilianEmergencyState
{
    IdleNormalLife = 0,
    WalkingRoaming = 1,
    DisasterDetection = 2,
    Panic = 3,
    Evacuation = 4,
    SeekingHelp = 5,
    HelpingInjuredCivilians = 6,
    SafeRecovering = 7
}

/// <summary>
/// Staggered, Meta-Quest-2-friendly 8-state emergency AI for restored Creator Level 2 Human civilians
/// in Destroyer Mode. Uses NavMeshAgent when available with terrain-steering fallback, avoids intact
/// buildings and active hazards/rubble, supports disaster-specific evacuation, and provides a safe
/// healthy-to-injured helping interaction. Never attaches or acts as a DestroyerTarget.
/// </summary>
public sealed class DestroyerCivilianEmergencyAI : MonoBehaviour
{
    private const float WalkSpeedBase = 1.15f;
    private const float EvacSpeedBase = 2.45f;
    private const float PanicSpeedBase = 3.15f;
    private const float InjuredSpeedBase = 0.48f;
    private const float HelpApproachSpeedBase = 2.65f;

    private static readonly List<DestroyerCivilianEmergencyAI> ActiveCivilians =
        new List<DestroyerCivilianEmergencyAI>(32);

    private static readonly HashSet<CivilianEmergencyState> ObservedStatesSession =
        new HashSet<CivilianEmergencyState>();

    private static int _totalInjuredEvents;
    private static int _totalHelpsCompleted;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticCounters()
    {
        ActiveCivilians.Clear();
        ObservedStatesSession.Clear();
        _totalInjuredEvents = 0;
        _totalHelpsCompleted = 0;
    }

    public static IReadOnlyList<DestroyerCivilianEmergencyAI> AllCivilians => ActiveCivilians;
    public static int TotalHelpsCompleted => _totalHelpsCompleted;
    public static int TotalInjuredEvents => _totalInjuredEvents;
    public static IReadOnlyCollection<CivilianEmergencyState> ObservedStates => ObservedStatesSession;

    private DestroyerLevelController _controller;
    private CreationLevel2CreatureLife _life;
    private NavMeshAgent _agent;
    private MeshCollider _terrain;

    private CivilianEmergencyState _state = CivilianEmergencyState.IdleNormalLife;
    private bool _initialized;
    private bool _useNavMesh;
    private int _civilianIndex;

    private float _speedMultiplier = 1f;
    private float _reactionDelay = 0.25f;
    private float _decisionInterval = 0.55f;
    private float _nextDecisionTime;
    private float _stateTimer;
    private float _assistProgress;
    private float _injuryCooldown;
    private float _scatterAngleDeg;
    private float _sectorAngleRad;

    private Vector3 _destination;
    private bool _hasDestination;
    private Vector3 _lastPerceivedHazard;
    private DestroyerHazardKind _lastHazardKind;
    private bool _hasBeenInjuredOnce;

    private DestroyerCivilianEmergencyAI _helpTarget;
    private DestroyerCivilianEmergencyAI _claimedBy;

    public CivilianEmergencyState CurrentState => _state;
    public bool IsSeekingHelp => _state == CivilianEmergencyState.SeekingHelp;
    public bool IsHelping => _state == CivilianEmergencyState.HelpingInjuredCivilians;
    public bool UsesNavMeshAgent => _useNavMesh && _agent != null && _agent.enabled && _agent.isOnNavMesh;

    public void Initialize(DestroyerLevelController controller, CreationLevel2CreatureLife life,
        MeshCollider terrain, int civilianIndex)
    {
        if (_initialized)
            return;

        _controller = controller;
        _life = life;
        _terrain = terrain;
        _civilianIndex = civilianIndex;

        // Per-NPC diversity so reactions, speeds, and evacuation routes vary naturally.
        float hash = Mathf.Abs(Mathf.Sin((civilianIndex + 1) * 12.9898f) * 43758.5453f);
        float frac = hash - Mathf.Floor(hash);
        _speedMultiplier = Mathf.Lerp(0.86f, 1.18f, frac);
        _reactionDelay = Mathf.Lerp(0.14f, 0.62f, (civilianIndex % 7) / 6f);
        _decisionInterval = Mathf.Lerp(0.45f, 0.78f, ((civilianIndex * 3) % 7) / 6f);
        _scatterAngleDeg = Mathf.Lerp(-38f, 38f, ((civilianIndex * 5) % 9) / 8f);
        _sectorAngleRad = civilianIndex * 2.39996323f;

        if (_life != null && _life.TryGetTerrainHeightAt(transform.position, out float groundY))
        {
            Vector3 grounded = transform.position;
            grounded.y = groundY + 0.02f;
            transform.position = grounded;
        }

        SetupNavMeshAgent();

        _state = CivilianEmergencyState.IdleNormalLife;
        ObservedStatesSession.Add(_state);
        _stateTimer = Random.Range(0.4f, 2.2f);
        _nextDecisionTime = Time.time + Random.Range(0.05f, _decisionInterval);
        _initialized = true;

        if (!ActiveCivilians.Contains(this))
            ActiveCivilians.Add(this);
    }

    private void OnEnable()
    {
        if (_initialized && !ActiveCivilians.Contains(this))
            ActiveCivilians.Add(this);
    }

    private void OnDisable()
    {
        ActiveCivilians.Remove(this);
        ClearHelpClaims();
        if (_agent != null && _agent.enabled)
        {
            if (_agent.isOnNavMesh)
                _agent.ResetPath();
            _agent.enabled = false;
        }
    }

    private void OnDestroy()
    {
        ActiveCivilians.Remove(this);
        ClearHelpClaims();
    }

    /// <summary>Immediate notification hook from DestroyerLevelController when impacts or threats occur.</summary>
    public void NotifyHazardEvent(DestroyerHazardKind kind, Vector3 origin, float radius, Vector3 endPoint = default)
    {
        if (!isActiveAndEnabled || !_initialized)
            return;

        float detectRadius = radius + 12f;
        float dist = ComputeHazardDistanceXZ(kind, origin, endPoint, transform.position);
        if (dist > detectRadius)
            return;

        _lastPerceivedHazard = origin;
        _lastHazardKind = kind;

        // Strong close-range blast or meteorite strike can injure a subset of civilians into SeekingHelp.
        if ((kind == DestroyerHazardKind.Explosion || kind == DestroyerHazardKind.MeteoriteImpact) &&
            dist <= Mathf.Max(5.5f, radius * 1.15f) &&
            _injuryCooldown <= 0f &&
            _state != CivilianEmergencyState.SeekingHelp &&
            _state != CivilianEmergencyState.HelpingInjuredCivilians)
        {
            if (!_hasBeenInjuredOnce && ShouldBecomeInjured())
            {
                EnterSeekingHelp();
                return;
            }
        }

        if (_state == CivilianEmergencyState.IdleNormalLife ||
            _state == CivilianEmergencyState.WalkingRoaming ||
            _state == CivilianEmergencyState.SafeRecovering)
        {
            TransitionTo(CivilianEmergencyState.DisasterDetection);
        }
        else if (_state == CivilianEmergencyState.Evacuation && dist <= Mathf.Max(7.0f, radius))
        {
            TransitionTo(CivilianEmergencyState.Panic);
        }
    }

    private void Update()
    {
        if (!_initialized || _controller == null)
            return;

        float dt = Time.deltaTime;
        if (_injuryCooldown > 0f)
            _injuryCooldown -= dt;

        // Stagger expensive perception, destination selection, and helper scans across frames.
        if (Time.time >= _nextDecisionTime)
        {
            _nextDecisionTime = Time.time + _decisionInterval;
            EvaluateDecisionTick();
        }

        TickStateBehavior(dt);
    }

    private void EvaluateDecisionTick()
    {
        bool hazardDetected = TrySenseNearestThreat(out DestroyerHazardKind sensedKind, out Vector3 sensedOrigin,
            out Vector3 sensedEnd, out float sensedDist, out float sensedDangerRadius);

        if (hazardDetected)
        {
            _lastPerceivedHazard = sensedOrigin;
            _lastHazardKind = sensedKind;
        }

        switch (_state)
        {
            case CivilianEmergencyState.IdleNormalLife:
                if (hazardDetected)
                    TransitionTo(CivilianEmergencyState.DisasterDetection);
                break;

            case CivilianEmergencyState.WalkingRoaming:
                if (hazardDetected)
                    TransitionTo(CivilianEmergencyState.DisasterDetection);
                else if (!_hasDestination || HasReachedDestination(0.7f))
                    TransitionTo(CivilianEmergencyState.IdleNormalLife);
                break;

            case CivilianEmergencyState.DisasterDetection:
                if (_stateTimer <= 0f)
                {
                    if (hazardDetected && sensedDist <= sensedDangerRadius + 3.5f)
                        TransitionTo(CivilianEmergencyState.Panic);
                    else if (hazardDetected)
                        TransitionTo(CivilianEmergencyState.Evacuation);
                    else
                        TransitionTo(CivilianEmergencyState.WalkingRoaming);
                }
                break;

            case CivilianEmergencyState.Panic:
                if (_stateTimer <= 0f || (!hazardDetected || sensedDist > sensedDangerRadius + 7.5f))
                    TransitionTo(CivilianEmergencyState.Evacuation);
                else
                    PickEscapeDestination(sensedKind, sensedOrigin, sensedEnd, true);
                break;

            case CivilianEmergencyState.Evacuation:
                if (!hazardDetected && _hasDestination && HasReachedDestination(1.1f))
                {
                    TransitionTo(CivilianEmergencyState.SafeRecovering);
                    break;
                }

                if (hazardDetected && sensedDist <= sensedDangerRadius * 0.9f &&
                    sensedKind != DestroyerHazardKind.Flood && sensedKind != DestroyerHazardKind.DestroyedRubble)
                {
                    TransitionTo(CivilianEmergencyState.Panic);
                    break;
                }

                if (TryClaimNearbyInjuredCivilian())
                    break;

                if (!_hasDestination || HasReachedDestination(1.0f) || IsPointDangerous(_destination))
                    PickEscapeDestination(_lastHazardKind, _lastPerceivedHazard, sensedEnd, false);
                break;

            case CivilianEmergencyState.SeekingHelp:
                // Crawl slightly away if immediate flood or blast threatens while waiting for assistance.
                if (hazardDetected && sensedDist <= Mathf.Max(5.5f, sensedDangerRadius * 0.85f))
                {
                    Vector3 crawlTarget = ComputeSpreadOffsetFromHazard(sensedOrigin, 6f);
                    SetMoveTarget(crawlTarget, InjuredSpeedBase);
                }
                else
                {
                    StopMoving();
                }
                break;

            case CivilianEmergencyState.HelpingInjuredCivilians:
                if (_helpTarget == null || !_helpTarget.isActiveAndEnabled || !_helpTarget.IsSeekingHelp)
                {
                    ClearHelpClaims();
                    TransitionTo(CivilianEmergencyState.Evacuation);
                    break;
                }

                // Abort rescue if our own position or the injured location becomes unsafe.
                if (hazardDetected && sensedDist <= Mathf.Max(5.5f, sensedDangerRadius * 0.85f) ||
                    !IsLocationSafeForHelp(_helpTarget.transform.position))
                {
                    ClearHelpClaims();
                    TransitionTo(CivilianEmergencyState.Panic);
                    break;
                }

                SetMoveTarget(_helpTarget.transform.position, HelpApproachSpeedBase);
                break;

            case CivilianEmergencyState.SafeRecovering:
                if (hazardDetected && (sensedDist <= sensedDangerRadius + 5.0f ||
                    (_controller.HasActiveFlood && transform.position.y < _controller.ActiveFloodWaterY + 0.9f)))
                {
                    TransitionTo(CivilianEmergencyState.DisasterDetection);
                }
                break;
        }
    }

    private void TickStateBehavior(float dt)
    {
        if (_stateTimer > 0f)
            _stateTimer -= dt;

        bool moving = false;
        float speedScale = 1f;

        switch (_state)
        {
            case CivilianEmergencyState.IdleNormalLife:
                if (_stateTimer <= 0f)
                    TransitionTo(CivilianEmergencyState.WalkingRoaming);
                break;

            case CivilianEmergencyState.WalkingRoaming:
                moving = MoveAlongCurrentPlan(dt, WalkSpeedBase * _speedMultiplier);
                speedScale = 1f;
                break;

            case CivilianEmergencyState.DisasterDetection:
                FacePoint(_lastPerceivedHazard, dt, 300f);
                break;

            case CivilianEmergencyState.Panic:
                moving = MoveAlongCurrentPlan(dt, PanicSpeedBase * _speedMultiplier);
                speedScale = 2.15f;
                break;

            case CivilianEmergencyState.Evacuation:
                moving = MoveAlongCurrentPlan(dt, EvacSpeedBase * _speedMultiplier);
                speedScale = 1.7f;
                break;

            case CivilianEmergencyState.SeekingHelp:
                moving = _hasDestination && MoveAlongCurrentPlan(dt, InjuredSpeedBase);
                speedScale = 0.55f;
                break;

            case CivilianEmergencyState.HelpingInjuredCivilians:
                if (_helpTarget != null && _helpTarget.IsSeekingHelp)
                {
                    float dist = Vector3.Distance(transform.position, _helpTarget.transform.position);
                    if (dist <= 1.75f)
                    {
                        StopMoving();
                        FacePoint(_helpTarget.transform.position, dt, 320f);
                        _assistProgress += dt;
                        if (_assistProgress >= 1.25f)
                        {
                            _helpTarget.CompleteAssistedRecovery();
                            _totalHelpsCompleted++;
                            ClearHelpClaims();
                            TransitionTo(CivilianEmergencyState.Evacuation);
                        }
                    }
                    else
                    {
                        moving = MoveAlongCurrentPlan(dt, HelpApproachSpeedBase * _speedMultiplier);
                        speedScale = 1.85f;
                    }
                }
                break;

            case CivilianEmergencyState.SafeRecovering:
                StopMoving();
                break;
        }

        if (_life != null)
            _life.StepExternalAnimation(dt, moving, speedScale);
    }

    private void TransitionTo(CivilianEmergencyState next)
    {
        _state = next;
        ObservedStatesSession.Add(next);

        switch (next)
        {
            case CivilianEmergencyState.IdleNormalLife:
                _stateTimer = Random.Range(1.0f, 3.0f);
                StopMoving();
                break;

            case CivilianEmergencyState.WalkingRoaming:
                PickRoamingDestination();
                break;

            case CivilianEmergencyState.DisasterDetection:
                _stateTimer = _reactionDelay;
                StopMoving();
                break;

            case CivilianEmergencyState.Panic:
                _stateTimer = Random.Range(1.3f, 2.4f);
                PickEscapeDestination(_lastHazardKind, _lastPerceivedHazard, default, true);
                break;

            case CivilianEmergencyState.Evacuation:
                PickEscapeDestination(_lastHazardKind, _lastPerceivedHazard, default, false);
                break;

            case CivilianEmergencyState.SeekingHelp:
                _hasBeenInjuredOnce = true;
                _totalInjuredEvents++;
                _injuryCooldown = 12f;
                StopMoving();
                break;

            case CivilianEmergencyState.HelpingInjuredCivilians:
                _assistProgress = 0f;
                break;

            case CivilianEmergencyState.SafeRecovering:
                StopMoving();
                break;
        }
    }

    private void EnterSeekingHelp()
    {
        ClearHelpClaims();
        TransitionTo(CivilianEmergencyState.SeekingHelp);
    }

    private void CompleteAssistedRecovery()
    {
        _claimedBy = null;
        TransitionTo(CivilianEmergencyState.Evacuation);
    }

    private bool ShouldBecomeInjured()
    {
        int currentlyInjured = 0;
        for (int i = 0; i < ActiveCivilians.Count; i++)
        {
            if (ActiveCivilians[i] != null && ActiveCivilians[i].IsSeekingHelp)
                currentlyInjured++;
        }

        // Keep at most ~25% injured at once so healthy civilians remain available to help.
        if (currentlyInjured >= Mathf.Max(2, ActiveCivilians.Count / 4))
            return false;

        return (_civilianIndex % 4 == 0) || Random.value < 0.35f;
    }

    private bool TryClaimNearbyInjuredCivilian()
    {
        // Only some healthy civilians pause to help so others continue evacuating.
        if (_helpTarget != null)
            return true;

        DestroyerCivilianEmergencyAI best = null;
        float bestDistSq = 16f * 16f;

        for (int i = 0; i < ActiveCivilians.Count; i++)
        {
            DestroyerCivilianEmergencyAI candidate = ActiveCivilians[i];
            if (candidate == null || candidate == this || !candidate.isActiveAndEnabled || !candidate.IsSeekingHelp)
                continue;
            if (candidate._claimedBy != null && candidate._claimedBy != this)
                continue;
            if (!IsLocationSafeForHelp(candidate.transform.position))
                continue;

            float dSq = (candidate.transform.position - transform.position).sqrMagnitude;
            if (dSq < bestDistSq)
            {
                bestDistSq = dSq;
                best = candidate;
            }
        }

        if (best == null)
            return false;

        best._claimedBy = this;
        _helpTarget = best;
        TransitionTo(CivilianEmergencyState.HelpingInjuredCivilians);
        SetMoveTarget(best.transform.position, HelpApproachSpeedBase);
        return true;
    }

    private bool IsLocationSafeForHelp(Vector3 pos)
    {
        if (_controller == null)
            return false;

        if (_controller.HasActiveFlood && pos.y < _controller.ActiveFloodWaterY + 0.35f)
            return false;

        IReadOnlyList<DestroyerHazardZone> hazards = _controller.ActiveHazards;
        for (int i = 0; i < hazards.Count; i++)
        {
            DestroyerHazardZone h = hazards[i];
            if (!h.IsActive || h.kind == DestroyerHazardKind.DestroyedRubble)
                continue;

            float safeDist = Mathf.Max(5.5f, h.radius);
            if (ComputeHazardDistanceXZ(h.kind, h.origin, h.endPoint, pos) < safeDist)
                return false;
        }
        return true;
    }

    private void ClearHelpClaims()
    {
        if (_helpTarget != null)
        {
            if (_helpTarget._claimedBy == this)
                _helpTarget._claimedBy = null;
            _helpTarget = null;
        }
        if (_claimedBy != null && _claimedBy._helpTarget == this)
        {
            _claimedBy._helpTarget = null;
            _claimedBy = null;
        }
    }

    private bool TrySenseNearestThreat(out DestroyerHazardKind kind, out Vector3 origin,
        out Vector3 endPoint, out float distance, out float dangerRadius)
    {
        kind = default;
        origin = Vector3.zero;
        endPoint = Vector3.zero;
        distance = float.MaxValue;
        dangerRadius = 0f;

        if (_controller == null)
            return false;

        if (_controller.HasActiveFlood)
        {
            float waterY = _controller.ActiveFloodWaterY;
            float myGroundY = _life != null && _life.TryGetTerrainHeightAt(transform.position, out float gy)
                ? gy
                : transform.position.y;
            if (waterY >= myGroundY - 0.9f)
            {
                kind = DestroyerHazardKind.Flood;
                origin = new Vector3(0f, waterY, 15f);
                distance = Mathf.Max(0f, myGroundY - waterY);
                dangerRadius = 2.0f;
                return true;
            }
        }

        IReadOnlyList<DestroyerHazardZone> hazards = _controller.ActiveHazards;
        bool found = false;
        float bestUrgency = float.MaxValue;

        for (int i = 0; i < hazards.Count; i++)
        {
            DestroyerHazardZone h = hazards[i];
            if (!h.IsActive)
                continue;

            float senseRange = h.kind == DestroyerHazardKind.DestroyedRubble
                ? h.radius + 3.0f
                : h.radius + 14.0f;
            float d = ComputeHazardDistanceXZ(h.kind, h.origin, h.endPoint, transform.position);
            if (d > senseRange)
                continue;

            float urgency = h.kind == DestroyerHazardKind.DestroyedRubble ? d + 12f : d;
            if (urgency < bestUrgency)
            {
                bestUrgency = urgency;
                found = true;
                kind = h.kind;
                origin = h.origin;
                endPoint = h.endPoint;
                distance = d;
                dangerRadius = h.radius;
            }
        }

        return found;
    }

    private void PickRoamingDestination()
    {
        IReadOnlyList<Vector3> walkable = CreationLevel2CreatureLife.GetSharedWalkablePoints();
        if (walkable != null && walkable.Count > 0)
        {
            for (int attempt = 0; attempt < 8; attempt++)
            {
                Vector3 candidate = walkable[Random.Range(0, walkable.Count)];
                float dSq = (candidate - transform.position).sqrMagnitude;
                if (dSq > 9f && dSq < 400f && !IsPointDangerous(candidate))
                {
                    SetMoveTarget(candidate, WalkSpeedBase);
                    return;
                }
            }
        }

        float ang = _sectorAngleRad + Random.Range(-0.9f, 0.9f);
        Vector3 fallback = transform.position + new Vector3(Mathf.Cos(ang), 0f, Mathf.Sin(ang)) * Random.Range(4f, 9f);
        if (TryClampSafeGroundPoint(fallback, out Vector3 safe))
            SetMoveTarget(safe, WalkSpeedBase);
    }

    private void PickEscapeDestination(DestroyerHazardKind hazardKind, Vector3 hazardOrigin,
        Vector3 hazardEnd, bool immediatePanic)
    {
        float targetSpeed = immediatePanic ? PanicSpeedBase : EvacSpeedBase;

        // Laser: run perpendicular out of the active beam line segment.
        if (hazardKind == DestroyerHazardKind.LaserBeam && (hazardEnd - hazardOrigin).sqrMagnitude > 0.25f)
        {
            Vector3 beamDir = new Vector3(hazardEnd.x - hazardOrigin.x, 0f, hazardEnd.z - hazardOrigin.z).normalized;
            Vector3 perp = new Vector3(-beamDir.z, 0f, beamDir.x);
            float side = ((_civilianIndex % 2) == 0 ? 1f : -1f);
            Vector3 beamSafe = transform.position + (perp * side + RandomScatterVector() * 0.3f).normalized * Random.Range(9f, 15f);
            if (TryClampSafeGroundPoint(beamSafe, out Vector3 validBeamSafe))
            {
                SetMoveTarget(validBeamSafe, targetSpeed);
                return;
            }
        }

        // Flood: prioritize walkable points above rising water surface.
        IReadOnlyList<Vector3> walkable = CreationLevel2CreatureLife.GetSharedWalkablePoints();
        if (walkable != null && walkable.Count > 0 && !immediatePanic)
        {
            Vector3 bestSpot = Vector3.zero;
            float bestScore = float.MinValue;
            int step = Mathf.Max(1, walkable.Count / 28);
            int startIdx = _civilianIndex % step;

            for (int i = startIdx; i < walkable.Count; i += step)
            {
                Vector3 candidate = walkable[i];
                if (CreationLevel2CreatureLife.IsSolidObstacleAtPosition(candidate, 0.95f) ||
                    CreationLevel2CreatureLife.IsWaterHazardAtPosition(candidate, 0.95f))
                    continue;
                if (IsPointDangerous(candidate))
                    continue;

                float distFromMe = Vector2.Distance(new Vector2(candidate.x, candidate.z), new Vector2(transform.position.x, transform.position.z));
                if (distFromMe < 4f)
                    continue;

                float distFromHazard = ComputeHazardDistanceXZ(hazardKind, hazardOrigin, hazardEnd, candidate);
                float score = distFromHazard - distFromMe * 0.22f;
                if (_controller != null && _controller.HasActiveFlood)
                    score += (candidate.y - _controller.ActiveFloodWaterY) * 8.0f;

                // Slight per-NPC angular preference prevents everyone picking the exact same hill tile.
                Vector2 dirFromMe = new Vector2(candidate.x - transform.position.x, candidate.z - transform.position.z).normalized;
                Vector2 prefDir = new Vector2(Mathf.Cos(_sectorAngleRad), Mathf.Sin(_sectorAngleRad));
                score += Vector2.Dot(dirFromMe, prefDir) * 3.5f;

                if (score > bestScore)
                {
                    bestScore = score;
                    bestSpot = candidate;
                }
            }

            if (bestScore > float.MinValue)
            {
                SetMoveTarget(bestSpot, targetSpeed);
                return;
            }
        }

        Vector3 fallbackEscape = ComputeSpreadOffsetFromHazard(hazardOrigin, immediatePanic ? 11f : 16f);
        if (TryClampSafeGroundPoint(fallbackEscape, out Vector3 safeFallback))
            SetMoveTarget(safeFallback, targetSpeed);
        else
            SetMoveTarget(fallbackEscape, targetSpeed);
    }

    private Vector3 ComputeSpreadOffsetFromHazard(Vector3 hazardOrigin, float distance)
    {
        Vector3 away = transform.position - hazardOrigin;
        away.y = 0f;
        if (away.sqrMagnitude < 0.04f)
            away = new Vector3(Mathf.Cos(_sectorAngleRad), 0f, Mathf.Sin(_sectorAngleRad));
        away.Normalize();
        Quaternion spread = Quaternion.Euler(0f, _scatterAngleDeg, 0f);
        return transform.position + (spread * away) * distance;
    }

    private Vector3 RandomScatterVector()
    {
        return new Vector3(Mathf.Cos(_sectorAngleRad), 0f, Mathf.Sin(_sectorAngleRad));
    }

    private bool IsPointDangerous(Vector3 point)
    {
        if (_controller == null)
            return false;

        if (_controller.HasActiveFlood && point.y < _controller.ActiveFloodWaterY + 0.9f)
            return true;

        IReadOnlyList<DestroyerHazardZone> hazards = _controller.ActiveHazards;
        for (int i = 0; i < hazards.Count; i++)
        {
            DestroyerHazardZone h = hazards[i];
            if (!h.IsActive)
                continue;

            float avoidRadius = h.kind == DestroyerHazardKind.DestroyedRubble ? h.radius + 1.8f : h.radius + 4.5f;
            if (ComputeHazardDistanceXZ(h.kind, h.origin, h.endPoint, point) < avoidRadius)
                return true;
        }
        return false;
    }

    private bool TryClampSafeGroundPoint(Vector3 candidate, out Vector3 safePoint)
    {
        if (_useNavMesh && NavMesh.SamplePosition(candidate, out NavMeshHit navHit, 5.5f, 1 << 0))
        {
            if (!CreationLevel2CreatureLife.IsSolidObstacleAtPosition(navHit.position, 0.8f) &&
                !CreationLevel2CreatureLife.IsWaterHazardAtPosition(navHit.position, 0.8f))
            {
                safePoint = navHit.position;
                return true;
            }
        }

        if (_life != null && _life.TryGetTerrainHeightAt(candidate, out float y))
        {
            candidate.y = y + 0.02f;
            if (!CreationLevel2CreatureLife.IsSolidObstacleAtPosition(candidate, 0.8f) &&
                !CreationLevel2CreatureLife.IsWaterHazardAtPosition(candidate, 0.8f))
            {
                safePoint = candidate;
                return true;
            }
        }

        safePoint = transform.position;
        return false;
    }

    private void SetupNavMeshAgent()
    {
        _agent = GetComponent<NavMeshAgent>();
        if (_agent == null)
            _agent = gameObject.AddComponent<NavMeshAgent>();

        _agent.agentTypeID = 0;
        _agent.radius = 0.38f;
        _agent.height = 1.6f;
        _agent.stoppingDistance = 0.45f;
        _agent.speed = WalkSpeedBase * _speedMultiplier;
        _agent.acceleration = 9f;
        _agent.angularSpeed = 360f;
        _agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        _agent.avoidancePriority = 20 + (_civilianIndex % 60);

        bool navReady = CreationLevel2CreatureLife.IsNavMeshReadyForScene(gameObject.scene.handle);
        if (navReady && NavMesh.SamplePosition(transform.position, out NavMeshHit navHit, 6.0f, 1 << 0))
        {
            _agent.enabled = true;
            _agent.Warp(navHit.position);
            _useNavMesh = _agent.isOnNavMesh;
        }
        else
        {
            _agent.enabled = false;
            _useNavMesh = false;
        }
    }

    private void SetMoveTarget(Vector3 target, float speed)
    {
        _destination = target;
        _hasDestination = true;

        if (_useNavMesh && _agent != null && _agent.enabled && _agent.isOnNavMesh)
        {
            _agent.isStopped = false;
            _agent.speed = speed * _speedMultiplier;
            if (NavMesh.SamplePosition(target, out NavMeshHit navHit, 4.5f, 1 << 0))
                _destination = navHit.position;
            if (!_agent.SetDestination(_destination) || _agent.pathStatus == NavMeshPathStatus.PathInvalid)
            {
                // Safely disable NavMeshAgent pathing for this move if destination is off-mesh.
                _agent.ResetPath();
            }
        }
    }

    private void StopMoving()
    {
        _hasDestination = false;
        if (_useNavMesh && _agent != null && _agent.enabled && _agent.isOnNavMesh)
        {
            _agent.isStopped = true;
            _agent.ResetPath();
        }
    }

    private bool MoveAlongCurrentPlan(float dt, float speed)
    {
        if (!_hasDestination)
            return false;

        if (_useNavMesh && _agent != null && _agent.enabled && _agent.isOnNavMesh)
        {
            if (_agent.hasPath)
            {
                _agent.speed = speed;
                return _agent.velocity.sqrMagnitude > 0.04f;
            }
            if (_agent.pathPending)
                return false;
        }

        // Fallback terrain steering when NavMesh is missing or destination is unreachable via NavMesh.
        Vector3 flatToDest = _destination - transform.position;
        flatToDest.y = 0f;
        if (flatToDest.sqrMagnitude < 0.25f)
        {
            _hasDestination = false;
            return false;
        }

        Vector3 dir = flatToDest.normalized;
        Vector3 step = transform.position + dir * (speed * dt);
        if (CreationLevel2CreatureLife.IsSolidObstacleAtPosition(step, 0.8f) ||
            CreationLevel2CreatureLife.IsWaterHazardAtPosition(step, 0.8f))
        {
            Vector3 altDir = Quaternion.Euler(0f, (_civilianIndex % 2 == 0 ? 55f : -55f), 0f) * dir;
            step = transform.position + altDir * (speed * dt);
            if (CreationLevel2CreatureLife.IsSolidObstacleAtPosition(step, 0.8f) ||
                CreationLevel2CreatureLife.IsWaterHazardAtPosition(step, 0.8f))
            {
                return false;
            }
            dir = altDir;
        }

        if (_life != null && _life.TryGetTerrainHeightAt(step, out float y))
            step.y = y + 0.02f;
        transform.position = step;
        FacePoint(transform.position + dir, dt, 300f);
        return true;
    }

    private bool HasReachedDestination(float threshold)
    {
        Vector3 delta = _destination - transform.position;
        delta.y = 0f;
        return delta.sqrMagnitude <= threshold * threshold;
    }

    private void FacePoint(Vector3 point, float dt, float degPerSec)
    {
        Vector3 dir = point - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.001f)
            return;
        Quaternion targetRot = Quaternion.LookRotation(dir.normalized, Vector3.up);
        transform.rotation = Quaternion.RotateTowards(transform.rotation, targetRot, degPerSec * dt);
    }

    private static float ComputeHazardDistanceXZ(DestroyerHazardKind kind, Vector3 origin, Vector3 endPoint, Vector3 pos)
    {
        Vector2 p = new Vector2(pos.x, pos.z);
        Vector2 a = new Vector2(origin.x, origin.z);
        if (kind == DestroyerHazardKind.LaserBeam && (endPoint - origin).sqrMagnitude > 0.25f)
        {
            Vector2 b = new Vector2(endPoint.x, endPoint.z);
            Vector2 ab = b - a;
            float lenSq = ab.sqrMagnitude;
            float t = lenSq > 0.0001f ? Mathf.Clamp01(Vector2.Dot(p - a, ab) / lenSq) : 0f;
            Vector2 closest = a + ab * t;
            return Vector2.Distance(p, closest);
        }
        return Vector2.Distance(p, a);
    }
}
