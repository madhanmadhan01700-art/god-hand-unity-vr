using System;
using UnityEngine;

/// <summary>
/// Matching physical placement zone for Creation Levels 3 and 4.
/// </summary>
[RequireComponent(typeof(SphereCollider))]
public sealed class CreationObjectPlacementSocket : MonoBehaviour
{
    [SerializeField] private int requiredCategoryIndex;

    private Func<CreationObjectSeedToken, CreationObjectPlacementSocket, bool> _acceptHandler;
    private bool _consumed;

    public int RequiredCategoryIndex => requiredCategoryIndex;
    public bool IsConsumed => _consumed;

    public void Configure(int categoryIndex)
    {
        requiredCategoryIndex = categoryIndex;
    }

    public void Initialize(Func<CreationObjectSeedToken, CreationObjectPlacementSocket, bool> acceptHandler)
    {
        _acceptHandler = acceptHandler;
    }

    public void ConsumeZone()
    {
        if (_consumed)
            return;

        _consumed = true;
        foreach (Collider col in GetComponentsInChildren<Collider>(true))
            col.enabled = false;
        foreach (Renderer rend in GetComponentsInChildren<Renderer>(true))
            rend.enabled = false;
        gameObject.SetActive(false);
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_consumed || !gameObject.activeInHierarchy)
            return;

        CreationObjectSeedToken token = other.GetComponentInParent<CreationObjectSeedToken>();
        if (token == null || token.IsPlaced || !token.HasBeenGrabbed || token.CategoryIndex != requiredCategoryIndex)
            return;

        _acceptHandler?.Invoke(token, this);
    }
}
