using UnityEngine;

/// <summary>Accepts only the matching creation seed, then locks it into place.</summary>
[RequireComponent(typeof(Collider))]
public sealed class CreationLevel1Socket : MonoBehaviour
{
    [SerializeField] private CreationPieceKind requiredPiece;
    private CreationLevel1Controller _controller;
    private bool _filled;

    public CreationPieceKind RequiredPiece => requiredPiece;

    public void Initialize(CreationLevel1Controller controller)
    {
        _controller = controller;
    }

    /// <summary>Restores a previously accepted matching seed without firing placement twice.</summary>
    public bool RestorePlacedToken(CreationLevel1Token token)
    {
        if (_filled || token == null || token.Kind != requiredPiece || !token.PlaceAt(requiredPiece, transform))
            return false;

        _filled = true;
        return true;
    }

    private void OnTriggerEnter(Collider other)
    {
        if (_filled)
        {
            return;
        }

        CreationLevel1Token token = other.GetComponentInParent<CreationLevel1Token>();
        if (token != null && token.PlaceAt(requiredPiece, transform))
        {
            _filled = true;
            _controller?.RegisterPlacedPiece(requiredPiece);
        }
    }
}
