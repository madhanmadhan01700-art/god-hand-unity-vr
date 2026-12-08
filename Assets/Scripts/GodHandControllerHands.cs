using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit.Inputs;
using Unity.XR.CoreUtils;

/// <summary>
/// Adds one combined GOD HAND rigged-hands visual to each loaded XR Origin.
/// Hides only controller visual renderers after the hand mesh is initialized; tracking and XRI interactors remain enabled.
/// </summary>
public static class GodHandControllerHandsBootstrap
{
    private const string HandsResourcePath = "GodHand/FreeVRHandsRigged";

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    private static void RegisterSceneCallback()
    {
        SceneManager.sceneLoaded -= OnSceneLoaded;
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    private static void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        GameObject prefab = Resources.Load<GameObject>(HandsResourcePath);
        if (prefab == null)
        {
            Debug.LogWarning("[GOD HAND] Rigged hand resource was not found at Resources/" + HandsResourcePath + ".");
            return;
        }

        XROrigin[] origins = Object.FindObjectsByType<XROrigin>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < origins.Length; i++)
        {
            XROrigin origin = origins[i];
            if (origin == null || origin.GetComponentInChildren<GodHandControllerHands>(true) != null)
                continue;

            GameObject driverObject = new GameObject("GOD HAND Controller Hands");
            driverObject.transform.SetParent(origin.transform, false);
            GodHandControllerHands driver = driverObject.AddComponent<GodHandControllerHands>();
            driver.Initialize(origin, prefab);
        }
    }
}

/// <summary>
/// Drives the paired wrist roots from tracked controller poses and blends finger poses
/// from the existing XRI grip and trigger actions. This component does not select interactables.
/// </summary>
public sealed class GodHandControllerHands : MonoBehaviour
{
    [Header("Controller pose alignment")]
    [SerializeField, Range(0.55f, 1f)] private float handVisualScale = 0.72f;
    [Tooltip("Offsets are in each tracked controller's local space. Keep left and right calibration independent.")]
    [SerializeField] private Vector3 leftPositionOffset = Vector3.zero;
    [SerializeField] private Vector3 rightPositionOffset = Vector3.zero;
    [SerializeField] private Vector3 leftRotationOffset = Vector3.zero;
    [SerializeField] private Vector3 rightRotationOffset = Vector3.zero;
    [SerializeField] private bool hideControllerVisualsAfterInitialization = true;

    [Header("Gesture tuning")]
    [SerializeField, Range(30f, 120f)] private float fingerCurlDegrees = 88f;
    [SerializeField, Range(0f, 90f)] private float thumbOppositionDegrees = 48f;
    [Tooltip("Higher values make gestures settle more quickly while retaining eased movement.")]
    [SerializeField, Range(3f, 24f)] private float poseResponse = 14f;

    private Transform leftController;
    private Transform rightController;
    private Transform leftControllerVisualRoot;
    private Transform rightControllerVisualRoot;
    private Transform leftWrist;
    private Transform rightWrist;
    private Transform skeletonRoot;
    private Transform handsRoot;
    private Quaternion handRigBasisRotation;
    private Quaternion leftWristBindRotation;
    private Quaternion rightWristBindRotation;
    private InputAction leftGrip;
    private InputAction rightGrip;
    private InputAction leftTrigger;
    private InputAction rightTrigger;
    private readonly List<FingerBone> leftFingerBones = new List<FingerBone>();
    private readonly List<FingerBone> rightFingerBones = new List<FingerBone>();
    private readonly List<RendererState> controllerRendererStates = new List<RendererState>();
    private bool basePoseCaptured;
    private bool controllerVisualsHidden;
    private float leftGripValue;
    private float rightGripValue;
    private float leftTriggerValue;
    private float rightTriggerValue;
    private float leftGripVelocity;
    private float rightGripVelocity;
    private float leftTriggerVelocity;
    private float rightTriggerVelocity;

    private enum FingerKind { Thumb, Index, Middle, Ring, Pinky }

    private struct RendererState
    {
        public Renderer renderer;
        public bool wasEnabled;
    }

    private sealed class FingerBone
    {
        public Transform transform;
        public Quaternion baseRotation;
        public Vector3 flexAxis;
        public float flexSign;
        public float segmentWeight;
        public FingerKind kind;
        public int joint;
        public Vector3 oppositionAxis;
    }

    internal void Initialize(XROrigin origin, GameObject handsPrefab)
    {
        Transform rigRoot = origin.transform;
        leftController = FindDescendant(rigRoot, "Left Controller");
        rightController = FindDescendant(rigRoot, "Right Controller");

        GameObject hands = Instantiate(handsPrefab, rigRoot, false);
        hands.name = "GOD HAND Paired Hand Mesh";
        handsRoot = hands.transform;

        // This asset's idle Animator animates the same palm and finger bones driven here.
        // Disable only the runtime visual instance so it cannot fight controller poses.
        Animator handAnimator = hands.GetComponentInChildren<Animator>(true);
        if (handAnimator != null)
        {
            handAnimator.applyRootMotion = false;
            handAnimator.enabled = false;
        }

        // Preserve the source prefab's authored orientation and apply uniform visual scale.
        handRigBasisRotation = handsRoot.localRotation;
        handsRoot.localScale = Vector3.one * handVisualScale;

        leftWrist = FindDescendant(hands.transform, "J_Left");
        rightWrist = FindDescendant(hands.transform, "J_Right");
        skeletonRoot = FindDescendant(hands.transform, "Root");
        if (leftWrist == null || rightWrist == null || skeletonRoot == null)
        {
            Debug.LogError("[GOD HAND] Hand prefab is missing Root, J_Left, or J_Right.", hands);
            hands.SetActive(false);
            return;
        }

        leftWristBindRotation = leftWrist.localRotation;
        rightWristBindRotation = rightWrist.localRotation;
        leftControllerVisualRoot = FindControllerVisualRoot(leftController, "Left Controller Visual", "XR Controller Left");
        rightControllerVisualRoot = FindControllerVisualRoot(rightController, "Right Controller Visual", "XR Controller Right");
        CacheControllerVisuals(leftControllerVisualRoot);
        CacheControllerVisuals(rightControllerVisualRoot);

        BindActions();
        BuildFingerBoneList(hands.transform, "Left", leftFingerBones);
        BuildFingerBoneList(hands.transform, "Right", rightFingerBones);

        if (leftController == null || rightController == null)
            Debug.LogWarning("[GOD HAND] Could not find both controller tracking transforms under XR Origin.", origin);
        if (leftControllerVisualRoot == null || rightControllerVisualRoot == null)
            Debug.LogWarning("[GOD HAND] One or both controller model roots were not found. Controller visuals will be kept as fallback.", origin);
        if (leftGrip == null || rightGrip == null || leftTrigger == null || rightTrigger == null)
            Debug.LogWarning("[GOD HAND] Grip/trigger input actions were not found. Hands will remain in their open pose.", origin);

        if (hideControllerVisualsAfterInitialization && leftControllerVisualRoot != null && rightControllerVisualRoot != null)
            SetControllerModelsVisible(false);
    }

    private static Transform FindControllerVisualRoot(Transform controller, string rigVisualName, string legacyName)
    {
        Transform visual = FindDescendant(controller, rigVisualName);
        return visual != null ? visual : FindDescendant(controller, legacyName);
    }

    private void BindActions()
    {
        InputActionAsset actionAsset = null;
        InputActionManager[] managers = Object.FindObjectsByType<InputActionManager>(FindObjectsInactive.Exclude, FindObjectsSortMode.None);
        for (int i = 0; i < managers.Length && actionAsset == null; i++)
        {
            List<InputActionAsset> assets = managers[i].actionAssets;
            for (int a = 0; a < assets.Count; a++)
            {
                InputActionAsset candidate = assets[a];
                if (candidate != null && candidate.FindAction("XRI Left Interaction/Select Value", false) != null)
                {
                    actionAsset = candidate;
                    break;
                }
            }
        }

        if (actionAsset == null)
            return;

        leftGrip = actionAsset.FindAction("XRI Left Interaction/Select Value", false);
        rightGrip = actionAsset.FindAction("XRI Right Interaction/Select Value", false);
        leftTrigger = actionAsset.FindAction("XRI Left Interaction/Activate Value", false);
        rightTrigger = actionAsset.FindAction("XRI Right Interaction/Activate Value", false);
    }

    private void BuildFingerBoneList(Transform handRig, string side, List<FingerBone> result)
    {
        Transform palm = FindDescendant(handRig, "J_" + side + "_Hand");
        Transform wrist = FindDescendant(handRig, "J_" + side);
        Transform indexBase = FindDescendant(handRig, "J_" + side + "_HandIndex1");
        Transform pinkyBase = FindDescendant(handRig, "J_" + side + "_HandPinky1");
        Transform middleBase = FindDescendant(handRig, "J_" + side + "_HandMiddle1");
        Transform ringBase = FindDescendant(handRig, "J_" + side + "_HandRing1");
        if (palm == null || wrist == null || indexBase == null || pinkyBase == null)
            return;

        // Derive the palm width and palm-facing side from this hand's bind-pose geometry,
        // so mirrored left/right bones get the correct flex direction independently.
        Vector3 palmWidth = pinkyBase.position - indexBase.position;
        Vector3 fingerBaseCenter = (indexBase.position + pinkyBase.position +
                                    (middleBase != null ? middleBase.position : indexBase.position) +
                                    (ringBase != null ? ringBase.position : pinkyBase.position)) * 0.25f;
        Vector3 palmForward = fingerBaseCenter - wrist.position;
        Vector3 palmNormal = Vector3.Cross(palmWidth, palmForward).normalized;
        if (palmWidth.sqrMagnitude < 0.00001f || palmNormal.sqrMagnitude < 0.00001f)
        {
            palmWidth = palm.TransformDirection(Vector3.right);
            palmNormal = palm.TransformDirection(Vector3.forward);
        }
        palmWidth.Normalize();

        // The paired asset mirrors its left-hand local bone axes relative to the right.
        // Keep the right pose direction unchanged and invert only left-hand local rotations.
        float localMirrorSign = side == "Left" ? -1f : 1f;

        string[] fingerNames = { "Thumb", "Index", "Middle", "Ring", "Pinky" };
        FingerKind[] kinds = { FingerKind.Thumb, FingerKind.Index, FingerKind.Middle, FingerKind.Ring, FingerKind.Pinky };
        float[] weights = { 0.55f, 0.9f, 0.78f, 0.42f };

        for (int f = 0; f < fingerNames.Length; f++)
        {
            Transform thumbBase = f == 0 ? FindDescendant(handRig, "J_" + side + "_HandThumb1") : null;
            Vector3 thumbTowardIndex = thumbBase != null ? (indexBase.position - thumbBase.position).normalized : palmWidth;

            for (int joint = 1; joint <= 4; joint++)
            {
                Transform bone = FindDescendant(handRig, "J_" + side + "_Hand" + fingerNames[f] + joint);
                if (bone == null)
                    continue;

                Vector3 segmentDirection = GetSegmentDirection(bone);
                Vector3 flexMovement = Vector3.Cross(palmWidth, segmentDirection).normalized;
                float flexSign = (Vector3.Dot(flexMovement, palmNormal) >= 0f ? 1f : -1f) * localMirrorSign;
                Vector3 flexAxisLocal = bone.InverseTransformDirection(palmWidth).normalized;
                Vector3 oppositionAxisLocal = Vector3.zero;

                if (kinds[f] == FingerKind.Thumb)
                {
                    Vector3 oppositionAxisWorld = Vector3.Cross(segmentDirection, thumbTowardIndex).normalized;
                    if (oppositionAxisWorld.sqrMagnitude < 0.00001f)
                        oppositionAxisWorld = palmNormal;
                    oppositionAxisLocal = bone.InverseTransformDirection(oppositionAxisWorld).normalized * localMirrorSign;
                }

                result.Add(new FingerBone
                {
                    transform = bone,
                    flexAxis = flexAxisLocal,
                    flexSign = flexSign,
                    segmentWeight = weights[joint - 1],
                    kind = kinds[f],
                    joint = joint,
                    oppositionAxis = oppositionAxisLocal
                });
            }
        }
    }

    private static Vector3 GetSegmentDirection(Transform bone)
    {
        if (bone.childCount > 0)
        {
            Vector3 childDirection = bone.GetChild(0).position - bone.position;
            if (childDirection.sqrMagnitude > 0.00001f)
                return childDirection.normalized;
        }

        if (bone.parent != null)
        {
            Vector3 parentDirection = bone.position - bone.parent.position;
            if (parentDirection.sqrMagnitude > 0.00001f)
                return parentDirection.normalized;
        }

        return bone.forward;
    }

    private void LateUpdate()
    {
        if (leftWrist == null || rightWrist == null)
            return;

        if (!basePoseCaptured)
        {
            CaptureBaseRotations(leftFingerBones);
            CaptureBaseRotations(rightFingerBones);
            basePoseCaptured = true;
        }

        FollowSkeletonRoot();
        FollowController(leftWrist, leftController, leftWristBindRotation, leftPositionOffset, leftRotationOffset);
        FollowController(rightWrist, rightController, rightWristBindRotation, rightPositionOffset, rightRotationOffset);

        float smoothTime = 1f / Mathf.Max(1f, poseResponse);
        leftGripValue = Mathf.SmoothDamp(leftGripValue, ReadValue(leftGrip), ref leftGripVelocity, smoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
        rightGripValue = Mathf.SmoothDamp(rightGripValue, ReadValue(rightGrip), ref rightGripVelocity, smoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
        leftTriggerValue = Mathf.SmoothDamp(leftTriggerValue, ReadValue(leftTrigger), ref leftTriggerVelocity, smoothTime, Mathf.Infinity, Time.unscaledDeltaTime);
        rightTriggerValue = Mathf.SmoothDamp(rightTriggerValue, ReadValue(rightTrigger), ref rightTriggerVelocity, smoothTime, Mathf.Infinity, Time.unscaledDeltaTime);

        ApplyHandPose(leftFingerBones, leftGripValue, leftTriggerValue);
        ApplyHandPose(rightFingerBones, rightGripValue, rightTriggerValue);
    }

    private static void CaptureBaseRotations(List<FingerBone> bones)
    {
        for (int i = 0; i < bones.Count; i++)
            bones[i].baseRotation = bones[i].transform.localRotation;
    }

    private void FollowController(Transform wrist, Transform controller, Quaternion bindRotation, Vector3 positionOffset, Vector3 rotationOffset)
    {
        if (controller == null)
            return;

        Quaternion offsetRotation = handRigBasisRotation * bindRotation * Quaternion.Euler(rotationOffset);
        wrist.SetPositionAndRotation(
            controller.TransformPoint(positionOffset),
            controller.rotation * offsetRotation);
    }

    private void FollowSkeletonRoot()
    {
        if (skeletonRoot == null || leftController == null || rightController == null)
            return;

        Vector3 leftPosition = leftController.TransformPoint(leftPositionOffset);
        Vector3 rightPosition = rightController.TransformPoint(rightPositionOffset);
        Vector3 center = (leftPosition + rightPosition) * 0.5f;
        Quaternion leftRotation = leftController.rotation * handRigBasisRotation * Quaternion.Euler(leftRotationOffset);
        Quaternion rightRotation = rightController.rotation * handRigBasisRotation * Quaternion.Euler(rightRotationOffset);
        Quaternion centerRotation = Quaternion.Slerp(leftRotation, rightRotation, 0.5f);

        Vector3 rootOffset = centerRotation * Vector3.Scale(skeletonRoot.localPosition, handsRoot.localScale);
        handsRoot.SetPositionAndRotation(center - rootOffset, centerRotation);
    }

    /// <summary>Restores or hides only the renderers inside the XR controller model prefabs.</summary>
    public void SetControllerModelsVisible(bool visible)
    {
        for (int i = 0; i < controllerRendererStates.Count; i++)
        {
            RendererState state = controllerRendererStates[i];
            if (state.renderer != null)
                state.renderer.enabled = visible && state.wasEnabled;
        }

        controllerVisualsHidden = !visible;
    }

    [ContextMenu("Show Controller Model Fallback")]
    private void ShowControllerModelFallback()
    {
        SetControllerModelsVisible(true);
    }

    [ContextMenu("Hide Controller Models")]
    private void HideControllerModels()
    {
        SetControllerModelsVisible(false);
    }

    private void CacheControllerVisuals(Transform modelRoot)
    {
        if (modelRoot == null)
            return;

        Renderer[] renderers = modelRoot.GetComponentsInChildren<Renderer>(true);
        for (int i = 0; i < renderers.Length; i++)
        {
            controllerRendererStates.Add(new RendererState
            {
                renderer = renderers[i],
                wasEnabled = renderers[i].enabled
            });
        }
    }

    private void OnDisable()
    {
        if (controllerVisualsHidden)
            SetControllerModelsVisible(true);
    }

    private void ApplyHandPose(List<FingerBone> bones, float grip, float trigger)
    {
        // Full grip becomes a fist. A partial analog squeeze forms a point. Trigger alone
        // forms thumb-index opposition; the three remaining fingers stay relaxed.
        float fist = Smooth01(Mathf.InverseLerp(0.05f, 0.9f, grip));
        float point = Smooth01(Mathf.InverseLerp(0.16f, 0.34f, grip)) *
                      (1f - Smooth01(Mathf.InverseLerp(0.62f, 0.82f, grip))) *
                      (1f - Smooth01(Mathf.InverseLerp(0.12f, 0.34f, trigger)));
        float pinch = Smooth01(Mathf.InverseLerp(0.35f, 0.8f, trigger)) *
                      (1f - Smooth01(Mathf.InverseLerp(0.42f, 0.72f, grip)));

        for (int i = 0; i < bones.Count; i++)
        {
            FingerBone bone = bones[i];
            float curl;
            switch (bone.kind)
            {
                case FingerKind.Index:
                    curl = Mathf.Lerp(fist, pinch * 0.58f, pinch);
                    curl = Mathf.Lerp(curl, 0f, point);
                    break;
                case FingerKind.Thumb:
                    curl = Mathf.Max(fist * 0.72f, point * 0.22f);
                    curl = Mathf.Max(curl, pinch * 0.44f);
                    break;
                default:
                    curl = Mathf.Max(fist, point * 0.94f);
                    // Pinching leaves the middle, ring and little fingers softly relaxed.
                    curl = Mathf.Lerp(curl, fist * 0.18f, pinch);
                    break;
            }

            float angle = fingerCurlDegrees * bone.segmentWeight * curl * bone.flexSign;
            Quaternion pose = bone.baseRotation * Quaternion.AngleAxis(angle, bone.flexAxis);

            if (bone.kind == FingerKind.Thumb && bone.joint <= 3 && bone.oppositionAxis.sqrMagnitude > 0.00001f)
            {
                float jointOpposition = bone.joint == 1 ? 1f : (bone.joint == 2 ? 0.35f : 0.12f);
                float opposition = thumbOppositionDegrees * pinch * jointOpposition;
                pose *= Quaternion.AngleAxis(opposition, bone.oppositionAxis);
            }

            bone.transform.localRotation = pose;
        }
    }

    private static float Smooth01(float value)
    {
        value = Mathf.Clamp01(value);
        return value * value * (3f - 2f * value);
    }

    private static float ReadValue(InputAction action)
    {
        return action != null && action.enabled ? Mathf.Clamp01(action.ReadValue<float>()) : 0f;
    }

    private static Transform FindDescendant(Transform root, string exactName)
    {
        if (root == null)
            return null;
        if (root.name == exactName)
            return root;

        for (int i = 0; i < root.childCount; i++)
        {
            Transform found = FindDescendant(root.GetChild(i), exactName);
            if (found != null)
                return found;
        }
        return null;
    }
}


