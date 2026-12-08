using TMPro;
using UnityEngine;

[RequireComponent(typeof(SphereCollider))]
public sealed class CreationLevel2Socket : MonoBehaviour
{
    [SerializeField] private CreationCreatureKind requiredKind;
    [SerializeField] private CreationLevel2Controller controller;

    private bool _consumed;

    public CreationCreatureKind RequiredKind => requiredKind;
    public bool IsConsumed => _consumed;

    public void Configure(CreationCreatureKind kind, CreationLevel2Controller controller)
    {
        requiredKind = kind;
        this.controller = controller;
    }

    public void Initialize(CreationLevel2Controller controller)
    {
        this.controller = controller;
        _consumed = false;
        RemovePlacementDecorations();
    }

    /// <summary>Hides and disables this placement zone after its seed is accepted.</summary>
    public void ConsumeZone()
    {
        if (_consumed)
            return;

        _consumed = true;
        foreach (Collider col in GetComponentsInChildren<Collider>(true))
        {
            if (col != null)
                col.enabled = false;
        }
        foreach (Renderer rend in GetComponentsInChildren<Renderer>(true))
        {
            if (rend != null)
                rend.enabled = false;
        }
        gameObject.SetActive(false);
    }

    private void RemovePlacementDecorations()
    {
        if (!Application.isPlaying)
            return;

        RemoveGeneratedChild("Floating Category Label");
        RemoveGeneratedChild("Category Ground Marker");
        HideDecorativeMarker("Gold Placement Seal");
        HideDecorativeMarker("Blue Crystal Marker");

        // These original labels were disabled by the former runtime visual setup.
        // Keep them hidden so no category text reappears after removing the 3D labels.
        Transform zoneLabel = transform.Find("Zone Label");
        if (zoneLabel != null)
        {
            foreach (TMP_Text label in zoneLabel.GetComponentsInChildren<TMP_Text>(true))
                label.enabled = false;
        }
    }

    private void RemoveGeneratedChild(string childName)
    {
        Transform generated = transform.Find(childName);
        if (generated == null)
            return;

        generated.gameObject.SetActive(false);
        Destroy(generated.gameObject);
    }

    private void HideDecorativeMarker(string childName)
    {
        Transform marker = transform.Find(childName);
        if (marker == null)
            return;

        foreach (Renderer markerRenderer in marker.GetComponentsInChildren<Renderer>(true))
            markerRenderer.enabled = false;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_consumed || !gameObject.activeInHierarchy)
            return;

        CreationLevel2Token token = other.GetComponentInParent<CreationLevel2Token>();
        string tokenName = token != null ? token.name : "<no CreationLevel2Token>";
        string tokenKind = token != null ? token.Kind.ToString() : "<unknown>";
        string seedId = token != null ? token.SeedId : "<none>";
        LogPlacement($"TRIGGER ENTER zone='{name}' collider='{other.name}' token='{tokenName}' kind={tokenKind} seedId='{seedId}' requiredKind={requiredKind}");

        if (token == null)
        {
            LogPlacement($"REJECTED zone='{name}' collider='{other.name}' reason=collider has no CreationLevel2Token in its parent hierarchy", true);
            return;
        }

        if (token.IsPlaced)
        {
            LogPlacement($"REJECTED token='{tokenName}' kind={tokenKind} seedId='{seedId}' zone='{name}' reason=seed already placed", true);
            return;
        }

        if (!token.HasBeenGrabbed)
        {
            LogPlacement($"REJECTED token='{tokenName}' kind={tokenKind} seedId='{seedId}' zone='{name}' reason=seed was not intentionally grabbed", true);
            return;
        }

        if (token.Kind != requiredKind)
        {
            LogPlacement($"REJECTED token='{tokenName}' kind={token.Kind} seedId='{seedId}' zone='{name}' requiredKind={requiredKind} reason=wrong category", true);
            return;
        }

        if (controller == null)
        {
            LogPlacement($"REJECTED token='{tokenName}' kind={tokenKind} seedId='{seedId}' zone='{name}' reason=missing controller", true);
            return;
        }

        bool accepted = controller.TryAcceptToken(token, this);
        LogPlacement($"SOCKET RESULT={(accepted ? "ACCEPTED" : "REJECTED")} token='{tokenName}' kind={tokenKind} seedId='{seedId}' zone='{name}'");
    }

    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    private void LogPlacement(string message, bool warning = false)
    {
        string formatted = "[CreationLevel2Diag] " + message;
        if (warning)
            Debug.LogWarning(formatted, this);
        else
            Debug.Log(formatted, this);
    }
}