using System.Collections;
using UnityEngine;

/// <summary>
/// Marks a structure, tree, or vehicle as destructible in Destroyer Mode.
/// </summary>
public sealed class DestroyerTarget : MonoBehaviour
{
    private DestroyerLevelController _controller;
    private Collider[] _colliders;
    private float _submergeThresholdY;
    private bool _canFloodSubmerge = true;
    private bool _destroyed;

    public bool IsDestroyed => _destroyed;
    public bool CanFloodSubmerge => _canFloodSubmerge;

    public void Initialize(DestroyerLevelController controller, bool allowFloodSubmerge = true)
    {
        _controller = controller;
        _canFloodSubmerge = allowFloodSubmerge;
        _colliders = GetComponentsInChildren<Collider>(true);
        if (_colliders == null || _colliders.Length == 0)
        {
            BoxCollider fallback = gameObject.AddComponent<BoxCollider>();
            fallback.size = new Vector3(1.4f, 1.8f, 1.4f);
            fallback.center = new Vector3(0f, 0.9f, 0f);
            _colliders = new Collider[] { fallback };
        }

        Renderer[] renderers = GetComponentsInChildren<Renderer>(true);
        if (renderers.Length > 0)
        {
            Bounds b = renderers[0].bounds;
            for (int i = 1; i < renderers.Length; i++)
                b.Encapsulate(renderers[i].bounds);

            if (!_canFloodSubmerge || b.min.y > 3.5f)
            {
                _canFloodSubmerge = false;
                _submergeThresholdY = b.min.y + b.size.y * 0.45f;
            }
            else
            {
                _submergeThresholdY = Mathf.Clamp(b.min.y + b.size.y * 0.45f, 0.35f, 2.2f);
            }
        }
        else
        {
            _submergeThresholdY = transform.position.y + 0.6f;
        }
    }

    public bool TryFloodSubmerge(float waterSurfaceY)
    {
        if (_destroyed || !_canFloodSubmerge || waterSurfaceY < _submergeThresholdY)
            return false;

        DestroyWithImpact(transform.position + Vector3.up * 0.5f, 2f, isFlood: true);
        return true;
    }

    public bool DestroyWithImpact(Vector3 impactOrigin, float blastForce, bool isFlood = false)
    {
        if (_destroyed)
            return false;

        _destroyed = true;
        CreationLevel4VehicleMotion vehicleMotion = GetComponent<CreationLevel4VehicleMotion>();
        if (vehicleMotion != null)
            vehicleMotion.enabled = false;

        if (_colliders != null)
        {
            foreach (Collider col in _colliders)
                if (col != null) col.enabled = false;
        }

        _controller?.NotifyTargetDestroyed(this);
        if (!isFlood)
            _controller?.NotifyDisasterImpact(impactOrigin, Mathf.Max(6f, blastForce * 1.5f));
        StartCoroutine(CollapseRoutine(impactOrigin, blastForce, isFlood));
        return true;
    }

    private IEnumerator CollapseRoutine(Vector3 impactOrigin, float blastForce, bool isFlood)
    {
        Vector3 away = transform.position - impactOrigin;
        away.y = 0f;
        if (away.sqrMagnitude < 0.01f)
            away = Random.insideUnitSphere;
        away.y = 0f;
        away.Normalize();

        Vector3 tiltAxis = Vector3.Cross(Vector3.up, away).normalized;
        if (tiltAxis.sqrMagnitude < 0.01f)
            tiltAxis = Vector3.right;

        float elapsed = 0f;
        float duration = isFlood ? 1.1f : 0.65f;
        Vector3 startPos = transform.position;
        Quaternion startRot = transform.rotation;
        Vector3 startScale = transform.localScale;
        float drift = isFlood ? 0.6f : Mathf.Clamp(blastForce * 0.25f, 0.8f, 3.0f);

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float ease = t * t;
            transform.position = startPos + away * (drift * t) + Vector3.down * (1.8f * ease);
            transform.rotation = Quaternion.AngleAxis(85f * t, tiltAxis) * startRot;
            transform.localScale = Vector3.Lerp(startScale, startScale * 0.1f, ease);
            yield return null;
        }

        gameObject.SetActive(false);
    }
}
