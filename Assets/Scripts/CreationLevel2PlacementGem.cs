using UnityEngine;

/// <summary>Applies a text-free category tint to a placement plate's inset gemstone.</summary>
[ExecuteAlways]
[DisallowMultipleComponent]
public sealed class CreationLevel2PlacementGem : MonoBehaviour
{
    [SerializeField] private CreationCreatureKind kind;
    [SerializeField] private Renderer targetRenderer;
    private MaterialPropertyBlock _properties;

    public void Configure(CreationCreatureKind creatureKind, Renderer renderer)
    {
        kind = creatureKind;
        targetRenderer = renderer;
        ApplyTint();
    }

    private void OnEnable() => ApplyTint();
    private void OnValidate() => ApplyTint();

    private void ApplyTint()
    {
        if (targetRenderer == null)
            targetRenderer = GetComponent<Renderer>();
        if (targetRenderer == null)
            return;

        if (_properties == null)
            _properties = new MaterialPropertyBlock();
        targetRenderer.GetPropertyBlock(_properties);
        Color tint = GetTint(kind);
        _properties.SetColor("_BaseColor", tint);
        _properties.SetColor("_Color", tint);
        targetRenderer.SetPropertyBlock(_properties);
    }

    private static Color GetTint(CreationCreatureKind creatureKind)
    {
        switch (creatureKind)
        {
            case CreationCreatureKind.Human: return new Color(0.54f, 0.91f, 1f);
            case CreationCreatureKind.Dog: return new Color(1f, 0.57f, 0.20f);
            case CreationCreatureKind.Cat: return new Color(0.78f, 0.52f, 1f);
            case CreationCreatureKind.Cow: return new Color(0.96f, 0.90f, 0.69f);
            case CreationCreatureKind.Goat: return new Color(0.45f, 0.88f, 0.52f);
            case CreationCreatureKind.Bird: return new Color(0.34f, 0.78f, 1f);
            case CreationCreatureKind.Fish: return new Color(0.19f, 0.49f, 1f);
            default: return Color.white;
        }
    }
}