using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Reusable grabbable seed token for Creation Levels 3 and 4.
/// Enforces intentional VR grab before zone acceptance and keeps unplaced seeds kinematic.
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(Collider), typeof(XRGrabInteractable))]
public sealed class CreationObjectSeedToken : MonoBehaviour
{
    [SerializeField] private int categoryIndex;
    [SerializeField] private GameObject seedVisual;

    private Rigidbody _body;
    private XRGrabInteractable _grabInteractable;
    private bool _placed;
    private bool _hasBeenGrabbed;

    public int CategoryIndex => categoryIndex;
    public bool IsPlaced => _placed;
    public bool HasBeenGrabbed => _hasBeenGrabbed;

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

        if (!_placed && (_grabInteractable == null || !_grabInteractable.isSelected))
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

    public void ConfigurePrefab(int index, GameObject visual)
    {
        categoryIndex = index;
        seedVisual = visual;
    }

    public void ConfigureInstance(int index)
    {
        categoryIndex = index;
        _placed = false;
        _hasBeenGrabbed = false;
        EnsureInteractableSetup();
        EnforceParkedPhysics();
        SyncGrabTargetPose();
    }

    public bool CanPlaceAs(int requiredCategoryIndex)
    {
        return !_placed && _hasBeenGrabbed && categoryIndex == requiredCategoryIndex;
    }

    public bool PlaceAt(int requiredCategoryIndex, Transform zone)
    {
        if (!CanPlaceAs(requiredCategoryIndex) || zone == null)
            return false;

        _placed = true;
        EnforceParkedPhysics();
        if (_grabInteractable != null)
            _grabInteractable.enabled = false;
        foreach (Collider col in GetComponents<Collider>())
            col.enabled = false;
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
        if (!_placed)
            _hasBeenGrabbed = true;
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        if (_placed)
            return;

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
            bool addedCollider = !_grabInteractable.colliders.Contains(rootCollider);
            if (addedCollider)
            {
                _grabInteractable.colliders.Add(rootCollider);
                if (_grabInteractable.enabled && gameObject.activeInHierarchy)
                {
                    _grabInteractable.enabled = false;
                    _grabInteractable.enabled = true;
                }
            }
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
