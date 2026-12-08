using UnityEngine;

/// <summary>
/// Provides lightweight disaster reactions (panic scatter, bird flight take-off, flood evasion)
/// for restored Creator Level 2 creatures inside Destroyer Mode without turning them into targets.
/// </summary>
public sealed class DestroyerCreatureReaction : MonoBehaviour
{
    private CreationLevel2CreatureLife _life;
    private CreationCreatureKind _kind;
    private bool _floodPanicked;
    private float _nextReactionTime;

    public void Initialize(CreationLevel2CreatureLife life, CreationCreatureKind kind)
    {
        _life = life;
        _kind = kind;
    }

    public void ReactToImpact(Vector3 origin, float triggerRadius)
    {
        if (!isActiveAndEnabled || _life == null || Time.time < _nextReactionTime)
            return;

        Vector3 delta = transform.position - origin;
        delta.y = 0f;
        if (delta.sqrMagnitude > triggerRadius * triggerRadius)
            return;

        _nextReactionTime = Time.time + 0.6f;
        float mult = _kind == CreationCreatureKind.Bird ? 1.55f : 2.0f;
        _life.TriggerDisasterPanic(origin, 3.5f, mult);
    }

    public void ReactToFloodLevel(float waterSurfaceY, Vector3 floodOrigin)
    {
        if (!isActiveAndEnabled || _life == null || _kind == CreationCreatureKind.Fish)
            return;

        // Ground creatures panic and run away as flood water approaches their feet.
        if (waterSurfaceY >= transform.position.y - 0.15f && (!_floodPanicked || Time.time >= _nextReactionTime))
        {
            _floodPanicked = true;
            _nextReactionTime = Time.time + 1.4f;
            _life.TriggerDisasterPanic(floodOrigin, 4.0f, 1.85f);
        }
    }
}
