using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[RequireComponent(typeof(Rigidbody), typeof(Collider), typeof(XRGrabInteractable))]
public sealed class CreationLevel2Token : MonoBehaviour
{
    [SerializeField] private CreationCreatureKind kind;
    [SerializeField] private GameObject seedVisual;

    private Rigidbody _body;
    private XRGrabInteractable _grabInteractable;
    private string _seedId;
    private bool _placed;
    private bool _hasBeenGrabbed;

    public CreationCreatureKind Kind => kind;
    public string SeedId => _seedId;
    public bool IsPlaced => _placed;
    public bool HasBeenGrabbed => _hasBeenGrabbed;
    public bool IsSelected => _grabInteractable != null && _grabInteractable.isSelected;
    public bool IsAuthorizedForPlacement => !_placed && _hasBeenGrabbed && !string.IsNullOrWhiteSpace(_seedId);

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
        _grabInteractable = GetComponent<XRGrabInteractable>();
        EnsureInteractableSetup();
        EnforceParkedPhysics();
    }

    private void OnEnable()
    {
        if (_grabInteractable == null)
            _grabInteractable = GetComponent<XRGrabInteractable>();

        EnsureInteractableSetup();
        if (_grabInteractable != null)
        {
            _grabInteractable.selectEntered.AddListener(OnSelectEntered);
            _grabInteractable.selectExited.AddListener(OnSelectExited);
        }

        if (!_placed && !IsSelected)
            EnforceParkedPhysics();
    }

    private void OnDisable()
    {
        if (_grabInteractable != null)
        {
            _grabInteractable.selectEntered.RemoveListener(OnSelectEntered);
            _grabInteractable.selectExited.RemoveListener(OnSelectExited);
        }
    }

    public void ConfigurePrefab(CreationCreatureKind creatureKind, GameObject visual)
    {
        kind = creatureKind;
        seedVisual = visual;
    }

    public void ConfigureInstance(CreationCreatureKind creatureKind, string seedId)
    {
        kind = creatureKind;
        _seedId = seedId;
        _placed = false;
        _hasBeenGrabbed = false;

        EnsureInteractableSetup();
        // Seeds are parked above the rack floor. Keep them kinematic and inactive until grabbed.
        EnforceParkedPhysics();
        SyncGrabTargetPose();
    }

    public bool CanPlaceAs(CreationCreatureKind requiredKind)
    {
        return !_placed && _hasBeenGrabbed && kind == requiredKind && !string.IsNullOrWhiteSpace(_seedId);
    }

    public bool PlaceAt(CreationCreatureKind requiredKind, Transform zone)
    {
        if (!CanPlaceAs(requiredKind) || zone == null)
            return false;

        _placed = true;
        if (_body == null) _body = GetComponent<Rigidbody>();
        if (_grabInteractable == null) _grabInteractable = GetComponent<XRGrabInteractable>();
        EnforceParkedPhysics();
        _grabInteractable.enabled = false;
        foreach (Collider collider in GetComponents<Collider>())
            collider.enabled = false;
        if (seedVisual != null)
            seedVisual.SetActive(false);
        transform.SetParent(zone, false);
        transform.localPosition = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        gameObject.SetActive(false);
        return true;
    }

    private void OnSelectEntered(SelectEnterEventArgs args)
    {
        if (_placed)
            return;

        _hasBeenGrabbed = true;
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        if (_placed)
            return;

        // Keep unplaced seeds kinematic after release so they cannot roll or fall into a zone.
        EnforceParkedPhysics();
        SyncGrabTargetPose();
    }

    private void EnsureInteractableSetup()
    {
        if (_placed)
            return;

        if (_grabInteractable == null)
            _grabInteractable = GetComponent<XRGrabInteractable>();

        if (_grabInteractable == null)
            return;

        if (_grabInteractable.interactionManager == null)
        {
            XRInteractionManager manager = FindObjectOfType<XRInteractionManager>();
            if (manager != null)
                _grabInteractable.interactionManager = manager;
        }

        if (_grabInteractable.interactionLayers.value == 0)
            _grabInteractable.interactionLayers = InteractionLayerMask.GetMask("Default");

        Collider rootCollider = GetComponent<Collider>();
        if (rootCollider != null)
        {
            rootCollider.enabled = true;
            rootCollider.isTrigger = false;
            if (!_grabInteractable.colliders.Contains(rootCollider))
                _grabInteractable.colliders.Add(rootCollider);
        }

        if (!_grabInteractable.enabled)
            _grabInteractable.enabled = true;
    }

    private void SyncGrabTargetPose()
    {
        if (_grabInteractable != null && !_grabInteractable.isSelected)
            _grabInteractable.SetTargetPose(new Pose(transform.position, transform.rotation));
    }

    private void EnforceParkedPhysics()
    {
        if (_body == null)
            _body = GetComponent<Rigidbody>();

        if (_body == null)
            return;

        if (!_body.isKinematic)
        {
            _body.velocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
        }
        _body.useGravity = false;
        _body.isKinematic = true;
        _body.position = transform.position;
        _body.rotation = transform.rotation;
    }
}
