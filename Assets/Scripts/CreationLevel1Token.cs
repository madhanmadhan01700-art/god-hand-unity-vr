using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>A small physics object the player can select and place at a matching shrine.</summary>
[RequireComponent(typeof(Rigidbody), typeof(Collider), typeof(XRGrabInteractable))]
public sealed class CreationLevel1Token : MonoBehaviour
{
    [SerializeField] private CreationPieceKind kind;

    private Rigidbody _body;
    private XRGrabInteractable _grabInteractable;
    private bool _placed;
    private bool _wasKinematicBeforeSelection;
    private bool _hasPositionSample;
    private Vector3 _lastSelectedPosition;
    private float _nextPositionSampleTime;

    private const float PositionSampleInterval = 0.25f;
    private const float PositionChangeThresholdSqr = 0.000001f;

    public CreationPieceKind Kind => kind;

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
        _grabInteractable = GetComponent<XRGrabInteractable>();
        _wasKinematicBeforeSelection = _body.isKinematic;
    }

    private void OnEnable()
    {
        if (_grabInteractable == null)
            return;

        _grabInteractable.selectEntered.AddListener(OnSelectEntered);
        _grabInteractable.selectExited.AddListener(OnSelectExited);
    }

    private void OnDisable()
    {
        if (_grabInteractable == null)
            return;

        _grabInteractable.selectEntered.RemoveListener(OnSelectEntered);
        _grabInteractable.selectExited.RemoveListener(OnSelectExited);
    }

    private void Update()
    {
        if (_grabInteractable == null || _body == null)
            return;

        if (!_grabInteractable.isSelected)
        {
            _wasKinematicBeforeSelection = _body.isKinematic;
            _hasPositionSample = false;
            return;
        }

        if (!_hasPositionSample)
        {
            _lastSelectedPosition = transform.position;
            _nextPositionSampleTime = Time.unscaledTime + PositionSampleInterval;
            _hasPositionSample = true;
            return;
        }

        if (Time.unscaledTime < _nextPositionSampleTime)
            return;

        Vector3 currentPosition = transform.position;
        Vector3 delta = currentPosition - _lastSelectedPosition;
        bool positionChanged = delta.sqrMagnitude > PositionChangeThresholdSqr;
        Debug.Log($"[CreationSeedDiagnostics] {kind} seed '{name}' selected position sample: positionChanged={positionChanged}, delta={delta:F4}, Rigidbody.isKinematic={_body.isKinematic}", this);

        _lastSelectedPosition = currentPosition;
        _nextPositionSampleTime = Time.unscaledTime + PositionSampleInterval;
    }

    private void OnSelectEntered(SelectEnterEventArgs args)
    {
        _hasPositionSample = true;
        _lastSelectedPosition = transform.position;
        _nextPositionSampleTime = Time.unscaledTime + PositionSampleInterval;

        Debug.Log($"[CreationSeedDiagnostics] selectEntered: {kind} seed '{name}'; Rigidbody.isKinematic before selection={_wasKinematicBeforeSelection}, during selection={_body.isKinematic}; position={transform.position}", this);
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        _hasPositionSample = false;

        Debug.Log($"[CreationSeedDiagnostics] selectExited: {kind} seed '{name}'; Rigidbody.isKinematic after selection={_body.isKinematic}; position={transform.position}", this);
    }

    public bool PlaceAt(CreationPieceKind requiredKind, Transform socket)
    {
        if (_placed || kind != requiredKind || socket == null)
        {
            return false;
        }

        _placed = true;
        _body.velocity = Vector3.zero;
        _body.angularVelocity = Vector3.zero;
        _body.useGravity = false;
        _body.isKinematic = true;
        _grabInteractable.enabled = false;
        transform.SetParent(socket, false);
        transform.localPosition = Vector3.up * 0.32f;
        transform.localRotation = Quaternion.identity;
        return true;
    }
}
