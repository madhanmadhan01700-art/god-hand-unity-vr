using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

/// <summary>
/// Implements all four VR Destroyer powers via XRGrabInteractable and active VR controllers:
/// 1) Flood: grabbable/tiltable low-poly water bucket pouring over the town.
/// 2) Bomb: throwable or trigger-aimed bomb with polygonal orange-yellow explosion + low-poly debris/smoke.
/// 3) Laser: red laser beam emitted directly from the active VR controller with restrained low-poly impact.
/// 4) Meteorite: faceted low-poly meteorites striking the town with orange-yellow burst + fragments/smoke.
/// </summary>
[RequireComponent(typeof(Rigidbody), typeof(Collider), typeof(XRGrabInteractable))]
public sealed class DestroyerPowerTool : MonoBehaviour
{
    [SerializeField] private DestroyerPowerKind powerKind = DestroyerPowerKind.Flood;
    [SerializeField] private DestroyerLevelController controller;
    [SerializeField] private Material effectMaterial;
    [SerializeField] private float blastRadius = 5.0f;

    private Rigidbody _body;
    private XRGrabInteractable _grab;
    private Vector3 _homePosition;
    private Quaternion _homeRotation;
    private bool _hasBeenGrabbed;
    private bool _releasedForImpact;
    private bool _detonated;
    private bool _laserActive;
    private bool _floodTriggered;
    private GameObject _floodPlane;
    private GameObject _pourStream;
    private float _floodHeight = -0.25f;
    private LineRenderer _laserBeam;
    private float _meteorCooldown;
    private float _laserEffectCooldown;
    private Transform _activeEmitter;
    private readonly List<XRBaseInputInteractor> _controllerInteractors = new List<XRBaseInputInteractor>();

    private static Mesh _facetedPolyMesh;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStaticCaches()
    {
        _facetedPolyMesh = null;
    }

    public void Configure(DestroyerPowerKind kind, DestroyerLevelController levelController, Material mat)
    {
        powerKind = kind;
        controller = levelController;
        effectMaterial = mat;
    }

    private void Awake()
    {
        _body = GetComponent<Rigidbody>();
        _grab = GetComponent<XRGrabInteractable>();
        _homePosition = transform.position;
        _homeRotation = transform.rotation;
        EnsureSetup();
        CacheControllerInteractors();
        SetParkedPhysics();
    }

    private void OnEnable()
    {
        EnsureSetup();
        CacheControllerInteractors();
        if (_grab != null)
        {
            _grab.selectEntered.AddListener(OnSelectEntered);
            _grab.selectExited.AddListener(OnSelectExited);
            _grab.activated.AddListener(OnActivated);
            _grab.deactivated.AddListener(OnDeactivated);
        }
    }

    private void OnDisable()
    {
        if (_grab != null)
        {
            _grab.selectEntered.RemoveListener(OnSelectEntered);
            _grab.selectExited.RemoveListener(OnSelectExited);
            _grab.activated.RemoveListener(OnActivated);
            _grab.deactivated.RemoveListener(OnDeactivated);
        }
    }

    private void Update()
    {
        if (controller == null || controller.IsCompleted)
        {
            if (_laserBeam != null) _laserBeam.enabled = false;
            SetPourStreamActive(false);
            return;
        }

        if (_meteorCooldown > 0f)
            _meteorCooldown -= Time.deltaTime;
        if (_laserEffectCooldown > 0f)
            _laserEffectCooldown -= Time.deltaTime;

        if (powerKind == DestroyerPowerKind.Flood)
        {
            UpdateFloodBucket();
        }
        else if (powerKind == DestroyerPowerKind.Laser)
        {
            UpdateLaserPower();
        }
    }

    private void UpdateFloodBucket()
    {
        bool isGrabbed = _grab != null && _grab.isSelected;
        float tiltAngle = Vector3.Angle(transform.up, Vector3.up);
        bool isTilted = isGrabbed && tiltAngle > 25f;
        bool pouring = isTilted || _floodTriggered;

        SetPourStreamActive(pouring);

        if (!pouring)
            return;

        EnsureFloodPlane();
        _floodHeight = Mathf.Min(3.4f, _floodHeight + Time.deltaTime * 0.7f);
        Vector3 p = _floodPlane.transform.position;
        p.y = _floodHeight;
        _floodPlane.transform.position = p;
        controller.ApplyFloodLevel(_floodHeight);
    }

    private void UpdateLaserPower()
    {
        XRBaseInputInteractor directControllerTrigger = FindActivatingControllerInteractor();
        if (directControllerTrigger != null)
        {
            _activeEmitter = ResolveEmitterTransform(directControllerTrigger);
            UpdateLaserBeam(_activeEmitter);
            return;
        }

        if (_laserActive && _grab != null && _grab.isSelected)
        {
            Transform emitter = _activeEmitter != null ? _activeEmitter : FindFallbackControllerTransform();
            UpdateLaserBeam(emitter != null ? emitter : transform);
            return;
        }

        if (_laserBeam != null && _laserBeam.enabled)
            _laserBeam.enabled = false;
    }

    private void OnCollisionEnter(Collision collision)
    {
        if (powerKind != DestroyerPowerKind.Bomb || !_hasBeenGrabbed || !_releasedForImpact || _detonated)
            return;

        if (collision.gameObject.name.Contains("XR Origin"))
            return;

        DetonateBomb(transform.position);
    }

    private void OnSelectEntered(SelectEnterEventArgs args)
    {
        _hasBeenGrabbed = true;
        _releasedForImpact = false;
        _detonated = false;

        if (args.interactorObject != null)
            _activeEmitter = ResolveEmitterTransform(args.interactorObject);
    }

    private void OnSelectExited(SelectExitEventArgs args)
    {
        _laserActive = false;
        _activeEmitter = null;
        if (_laserBeam != null) _laserBeam.enabled = false;

        if (powerKind == DestroyerPowerKind.Bomb && _hasBeenGrabbed && !_detonated)
        {
            _releasedForImpact = true;
            if (_body != null)
            {
                _body.isKinematic = false;
                _body.useGravity = true;
            }
            StartCoroutine(AutoDetonateFallback());
        }
        else if (powerKind != DestroyerPowerKind.Flood || !_floodTriggered)
        {
            ReturnHome();
        }
    }

    private void OnActivated(ActivateEventArgs args)
    {
        if (args.interactorObject != null)
            _activeEmitter = ResolveEmitterTransform(args.interactorObject);

        if (powerKind == DestroyerPowerKind.Flood)
        {
            _floodTriggered = true;
            EnsureFloodPlane();
        }
        else if (powerKind == DestroyerPowerKind.Bomb && !_detonated)
        {
            Vector3 impactPoint = AimedTownPoint(_activeEmitter != null ? _activeEmitter : transform, 12f);
            _hasBeenGrabbed = true;
            _releasedForImpact = true;
            StartCoroutine(LaunchBombProjectileRoutine(transform.position, impactPoint));
        }
        else if (powerKind == DestroyerPowerKind.Laser)
        {
            EnsureLaserBeam();
            _laserActive = true;
        }
        else if (powerKind == DestroyerPowerKind.Meteorite && _meteorCooldown <= 0f)
        {
            _meteorCooldown = 0.55f;
            LaunchMeteoriteStrike();
        }
    }

    private void OnDeactivated(DeactivateEventArgs args)
    {
        if (powerKind == DestroyerPowerKind.Laser)
        {
            _laserActive = false;
            if (_laserBeam != null) _laserBeam.enabled = false;
        }
    }

    /// <summary>Public trigger helper so tests or UI can activate the power cleanly.</summary>
    public void TriggerPowerAt(Vector3 targetPoint)
    {
        if (controller == null || controller.IsCompleted) return;
        switch (powerKind)
        {
            case DestroyerPowerKind.Flood:
                _floodTriggered = true;
                EnsureFloodPlane();
                break;
            case DestroyerPowerKind.Bomb:
                _hasBeenGrabbed = true;
                _releasedForImpact = true;
                DetonateBomb(targetPoint);
                break;
            case DestroyerPowerKind.Laser:
                controller.RegisterHazard(DestroyerHazardKind.LaserBeam, transform.position, 4.5f, 1.2f, targetPoint);
                controller.DestroyTargetsInRadius(targetPoint, 2.2f, 5f);
                SpawnLowPolyExplosion(targetPoint, new Color(1f, 0.15f, 0.1f), new Color(1f, 0.5f, 0.1f), 1.3f, 2, 1);
                break;
            case DestroyerPowerKind.Meteorite:
                StartCoroutine(MeteorStrikeRoutine(targetPoint));
                break;
        }
    }

    private void EnsureFloodPlane()
    {
        if (_floodPlane != null)
            return;

        _floodPlane = GameObject.CreatePrimitive(PrimitiveType.Cube);
        _floodPlane.name = "Great Flood Water";
        Collider col = _floodPlane.GetComponent<Collider>();
        if (col != null) Destroy(col);
        _floodPlane.transform.position = new Vector3(0f, -0.25f, 15f);
        _floodPlane.transform.localScale = new Vector3(70f, 0.1f, 70f);
        Renderer rend = _floodPlane.GetComponent<Renderer>();
        if (rend != null)
            rend.sharedMaterial = CreateWaterMaterial();
    }

    private void SetPourStreamActive(bool active)
    {
        if (!active)
        {
            if (_pourStream != null)
                _pourStream.SetActive(false);
            return;
        }

        if (_pourStream == null)
        {
            _pourStream = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            _pourStream.name = "Bucket Pour Stream";
            Collider col = _pourStream.GetComponent<Collider>();
            if (col != null) Destroy(col);
            Renderer rend = _pourStream.GetComponent<Renderer>();
            if (rend != null)
                rend.sharedMaterial = CreateWaterMaterial();
        }

        _pourStream.SetActive(true);
        Vector3 lip = transform.position + transform.forward * 0.25f - Vector3.up * 0.1f;
        float floorY = _floodPlane != null ? _floodPlane.transform.position.y : 0f;
        float height = Mathf.Max(0.4f, lip.y - floorY);
        _pourStream.transform.position = new Vector3(lip.x, floorY + height * 0.5f, lip.z);
        _pourStream.transform.localScale = new Vector3(0.24f, height * 0.5f, 0.24f);
    }

    private Material CreateWaterMaterial()
    {
        if (effectMaterial != null)
            return effectMaterial;
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(sh);
        mat.color = new Color(0.12f, 0.54f, 0.88f, 0.78f);
        return mat;
    }

    private IEnumerator AutoDetonateFallback()
    {
        yield return new WaitForSeconds(2.5f);
        if (_releasedForImpact && !_detonated)
            DetonateBomb(transform.position);
    }

    private IEnumerator LaunchBombProjectileRoutine(Vector3 startPos, Vector3 targetPos)
    {
        controller?.RegisterHazard(DestroyerHazardKind.BombThreat, targetPos, blastRadius + 2.5f, 0.55f);
        GameObject proj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        proj.name = "Launched Bomb";
        Collider col = proj.GetComponent<Collider>();
        if (col != null) Destroy(col);
        ApplyFacetedMesh(proj);
        proj.transform.localScale = Vector3.one * 0.42f;
        Renderer r = proj.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = GetLitColorMaterial(new Color(0.18f, 0.2f, 0.24f), false);

        float duration = 0.38f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            Vector3 p = Vector3.Lerp(startPos, targetPos, t);
            p.y += Mathf.Sin(t * Mathf.PI) * 1.6f;
            proj.transform.position = p;
            proj.transform.Rotate(Vector3.one * (240f * Time.deltaTime));
            yield return null;
        }

        Destroy(proj);
        DetonateBomb(targetPos);
    }

    private void DetonateBomb(Vector3 center)
    {
        if (_detonated) return;
        _detonated = true;
        _releasedForImpact = false;

        controller?.DestroyTargetsInRadius(center, blastRadius, 8f);
        SpawnLowPolyExplosion(center, new Color(1f, 0.78f, 0.12f), new Color(0.98f, 0.36f, 0.06f), blastRadius * 0.78f, 5, 3);
        StartCoroutine(RespawnAfterDelay(0.28f));
    }

    private IEnumerator RespawnAfterDelay(float delay)
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = false;
        yield return new WaitForSeconds(delay);
        ReturnHome();
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true)) r.enabled = true;
        _detonated = false;
        _hasBeenGrabbed = false;
        _releasedForImpact = false;
    }

    private void EnsureLaserBeam()
    {
        if (_laserBeam != null) return;
        _laserBeam = gameObject.AddComponent<LineRenderer>();
        _laserBeam.positionCount = 2;
        _laserBeam.startWidth = 0.06f;
        _laserBeam.endWidth = 0.03f;
        _laserBeam.useWorldSpace = true;
        Shader sh = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (sh != null)
        {
            Material mat = new Material(sh);
            mat.color = new Color(1f, 0.08f, 0.08f, 1f);
            _laserBeam.sharedMaterial = mat;
        }
        _laserBeam.startColor = new Color(1f, 0.06f, 0.06f, 1f);
        _laserBeam.endColor = new Color(1f, 0.22f, 0.08f, 1f);
    }

    private void UpdateLaserBeam(Transform emitter)
    {
        if (emitter == null)
            emitter = transform;

        EnsureLaserBeam();
        _laserBeam.enabled = true;
        Vector3 start = emitter.position;
        Vector3 dir = emitter.forward;
        Vector3 end = start + dir * 55f;

        if (Physics.Raycast(start, dir, out RaycastHit hit, 55f, ~0, QueryTriggerInteraction.Ignore))
        {
            end = hit.point;
            DestroyerTarget target = hit.collider.GetComponentInParent<DestroyerTarget>();
            if (target != null && !target.IsDestroyed)
            {
                target.DestroyWithImpact(hit.point, 6f);
                if (_laserEffectCooldown <= 0f)
                {
                    _laserEffectCooldown = 0.16f;
                    SpawnLowPolyExplosion(hit.point, new Color(1f, 0.18f, 0.08f), new Color(1f, 0.48f, 0.12f), 1.05f, 2, 1);
                }
            }
        }

        _laserBeam.SetPosition(0, start);
        _laserBeam.SetPosition(1, end);
        controller?.RegisterHazard(DestroyerHazardKind.LaserBeam, start, 4.5f, 0.25f, end);
    }

    private void LaunchMeteoriteStrike()
    {
        Transform emitter = _activeEmitter != null ? _activeEmitter : FindFallbackControllerTransform();
        if (emitter == null) emitter = transform;
        Vector3 impactPoint = AimedTownPoint(emitter, 14f);
        StartCoroutine(MeteorStrikeRoutine(impactPoint));
    }

    private Vector3 AimedTownPoint(Transform emitter, float fallbackDistance)
    {
        if (Physics.Raycast(emitter.position, emitter.forward, out RaycastHit hit, 60f, ~0, QueryTriggerInteraction.Ignore))
            return hit.point;

        Vector3 fallback = emitter.position + emitter.forward * fallbackDistance;
        fallback.y = 0f;
        return fallback;
    }

    private IEnumerator MeteorStrikeRoutine(Vector3 impactPoint)
    {
        controller?.RegisterHazard(DestroyerHazardKind.MeteoriteWarning, impactPoint, blastRadius + 3.5f, 0.75f);
        GameObject meteor = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        meteor.name = "Falling LowPoly Meteorite";
        Collider col = meteor.GetComponent<Collider>();
        if (col != null) Destroy(col);
        ApplyFacetedMesh(meteor);
        meteor.transform.localScale = new Vector3(1.55f, 1.35f, 1.55f);
        Renderer rend = meteor.GetComponent<Renderer>();
        if (rend != null)
            rend.sharedMaterial = GetLitColorMaterial(new Color(0.55f, 0.25f, 0.14f), true);

        Vector3 startPos = impactPoint + new Vector3(4.5f, 18f, -4.0f);
        meteor.transform.position = startPos;
        float duration = 0.62f;
        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            meteor.transform.position = Vector3.Lerp(startPos, impactPoint, t);
            meteor.transform.Rotate(new Vector3(140f, 190f, 90f) * Time.deltaTime);
            yield return null;
        }

        Destroy(meteor);
        controller?.DestroyTargetsInRadius(impactPoint, blastRadius + 1.5f, 10f);
        // Orange-yellow impact burst + low-poly rock fragments & restrained smoke; no cracked terrain.
        SpawnLowPolyExplosion(impactPoint, new Color(1f, 0.82f, 0.16f), new Color(1f, 0.36f, 0.06f), blastRadius, 5, 3);
    }

    private void SpawnLowPolyExplosion(Vector3 center, Color innerColor, Color outerColor, float maxScale,
        int debrisCount, int smokeCount)
    {
        StartCoroutine(PolyExplosionRoutine(center, innerColor, outerColor, maxScale));

        for (int i = 0; i < debrisCount; i++)
            StartCoroutine(DebrisChunkRoutine(center, i));

        for (int i = 0; i < smokeCount; i++)
            StartCoroutine(SmokePuffRoutine(center, i));
    }

    private IEnumerator PolyExplosionRoutine(Vector3 center, Color innerColor, Color outerColor, float maxScale)
    {
        GameObject outer = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        outer.name = "Poly Explosion Outer";
        Collider c1 = outer.GetComponent<Collider>();
        if (c1 != null) Destroy(c1);
        ApplyFacetedMesh(outer);
        outer.transform.position = center;
        Renderer r1 = outer.GetComponent<Renderer>();
        if (r1 != null) r1.sharedMaterial = GetLitColorMaterial(outerColor, true);

        GameObject inner = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        inner.name = "Poly Explosion Core";
        Collider c2 = inner.GetComponent<Collider>();
        if (c2 != null) Destroy(c2);
        ApplyFacetedMesh(inner);
        inner.transform.position = center;
        Renderer r2 = inner.GetComponent<Renderer>();
        if (r2 != null) r2.sharedMaterial = GetLitColorMaterial(innerColor, true);

        float elapsed = 0f;
        float duration = 0.36f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            float scaleOut = Mathf.Lerp(0.45f, maxScale * 1.15f, t);
            float scaleIn = Mathf.Lerp(0.35f, maxScale * 0.7f, t) * (1f - t * 0.65f);
            outer.transform.localScale = Vector3.one * scaleOut;
            inner.transform.localScale = Vector3.one * Mathf.Max(0.05f, scaleIn);
            outer.transform.Rotate(Vector3.up * (90f * Time.deltaTime));
            yield return null;
        }

        Destroy(inner);
        Destroy(outer);
    }

    private IEnumerator DebrisChunkRoutine(Vector3 origin, int index)
    {
        GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
        chunk.name = "LowPoly Debris";
        Collider col = chunk.GetComponent<Collider>();
        if (col != null) Destroy(col);
        chunk.transform.position = origin + Vector3.up * 0.25f;
        chunk.transform.localScale = Vector3.one * Random.Range(0.18f, 0.34f);
        Renderer r = chunk.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = GetLitColorMaterial(new Color(0.42f, 0.34f, 0.28f), false);

        float angle = index * 1.35f + Random.Range(-0.3f, 0.3f);
        Vector3 vel = new Vector3(Mathf.Cos(angle) * Random.Range(2.2f, 4.2f), Random.Range(3.2f, 5.2f), Mathf.Sin(angle) * Random.Range(2.2f, 4.2f));
        float elapsed = 0f;
        float duration = 0.55f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            vel.y -= 9.8f * Time.deltaTime;
            chunk.transform.position += vel * Time.deltaTime;
            chunk.transform.Rotate(new Vector3(180f, 220f, 120f) * Time.deltaTime);
            chunk.transform.localScale = Vector3.one * (0.28f * (1f - elapsed / duration));
            yield return null;
        }

        Destroy(chunk);
    }

    private IEnumerator SmokePuffRoutine(Vector3 origin, int index)
    {
        GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        puff.name = "LowPoly Smoke";
        Collider col = puff.GetComponent<Collider>();
        if (col != null) Destroy(col);
        ApplyFacetedMesh(puff);
        puff.transform.position = origin + new Vector3(Random.Range(-0.5f, 0.5f), 0.3f + index * 0.15f, Random.Range(-0.5f, 0.5f));
        Renderer r = puff.GetComponent<Renderer>();
        if (r != null) r.sharedMaterial = GetLitColorMaterial(new Color(0.55f, 0.56f, 0.58f), false);

        float elapsed = 0f;
        float duration = 0.65f;
        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            float t = Mathf.Clamp01(elapsed / duration);
            puff.transform.position += Vector3.up * (1.8f * Time.deltaTime);
            float scale = Mathf.Lerp(0.45f, 0.95f, t) * (1f - t * 0.5f);
            puff.transform.localScale = Vector3.one * Mathf.Max(0.05f, scale);
            yield return null;
        }

        Destroy(puff);
    }

    private static Material GetLitColorMaterial(Color color, bool emissive)
    {
        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
        Material mat = new Material(sh) { color = color };
        if (emissive && mat.HasProperty("_EmissionColor"))
        {
            mat.EnableKeyword("_EMISSION");
            mat.SetColor("_EmissionColor", color * 1.4f);
        }
        return mat;
    }

    private static void ApplyFacetedMesh(GameObject obj)
    {
        MeshFilter mf = obj.GetComponent<MeshFilter>();
        if (mf == null) return;
        if (_facetedPolyMesh == null)
            _facetedPolyMesh = BuildLowPolyOctahedronMesh();
        mf.sharedMesh = _facetedPolyMesh;
    }

    private static Mesh BuildLowPolyOctahedronMesh()
    {
        Vector3 top = new Vector3(0f, 0.6f, 0f);
        Vector3 bottom = new Vector3(0f, -0.6f, 0f);
        Vector3 n = new Vector3(0f, 0f, 0.6f);
        Vector3 s = new Vector3(0f, 0f, -0.6f);
        Vector3 e = new Vector3(0.6f, 0f, 0f);
        Vector3 w = new Vector3(-0.6f, 0f, 0f);

        Vector3[] tris =
        {
            top, e, n, top, n, w, top, w, s, top, s, e,
            bottom, n, e, bottom, w, n, bottom, s, w, bottom, e, s
        };

        int[] indices = new int[tris.Length];
        for (int i = 0; i < indices.Length; i++) indices[i] = i;

        Mesh mesh = new Mesh { name = "LowPolyOctahedron" };
        mesh.vertices = tris;
        mesh.triangles = indices;
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        return mesh;
    }

    private void CacheControllerInteractors()
    {
        _controllerInteractors.Clear();
        GameObject rig = GameObject.Find("XR Origin (XR Rig)");
        if (rig == null) return;
        XRBaseInputInteractor[] found = rig.GetComponentsInChildren<XRBaseInputInteractor>(true);
        foreach (XRBaseInputInteractor interactor in found)
        {
            if (interactor != null)
                _controllerInteractors.Add(interactor);
        }
    }

    private XRBaseInputInteractor FindActivatingControllerInteractor()
    {
        for (int i = 0; i < _controllerInteractors.Count; i++)
        {
            XRBaseInputInteractor interactor = _controllerInteractors[i];
            if (interactor != null && interactor.activateInput != null && interactor.activateInput.ReadIsPerformed())
                return interactor;
        }
        return null;
    }

    private Transform FindFallbackControllerTransform()
    {
        for (int i = 0; i < _controllerInteractors.Count; i++)
        {
            XRBaseInputInteractor interactor = _controllerInteractors[i];
            if (interactor != null && interactor.transform.parent != null &&
                interactor.transform.parent.name.Contains("Right"))
                return interactor.transform;
        }
        return _controllerInteractors.Count > 0 && _controllerInteractors[0] != null
            ? _controllerInteractors[0].transform
            : null;
    }

    private Transform ResolveEmitterTransform(IXRInteractor interactor)
    {
        if (interactor == null) return transform;
        return interactor.transform != null ? interactor.transform : transform;
    }

    private void ReturnHome()
    {
        transform.position = _homePosition;
        transform.rotation = _homeRotation;
        SetParkedPhysics();
        if (_grab != null && !_grab.isSelected)
            _grab.SetTargetPose(new Pose(transform.position, transform.rotation));
    }

    private void SetParkedPhysics()
    {
        if (_body == null) _body = GetComponent<Rigidbody>();
        if (_body == null) return;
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

    private void EnsureSetup()
    {
        if (_grab == null) _grab = GetComponent<XRGrabInteractable>();
        if (_grab == null) return;
        if (_grab.interactionManager == null)
        {
            XRInteractionManager mgr = FindObjectOfType<XRInteractionManager>();
            if (mgr != null) _grab.interactionManager = mgr;
        }
        if (_grab.interactionLayers.value == 0)
            _grab.interactionLayers = InteractionLayerMask.GetMask("Default");
        Collider col = GetComponent<Collider>();
        if (col != null)
        {
            col.enabled = true;
            col.isTrigger = false;
            if (!_grab.colliders.Contains(col))
                _grab.colliders.Add(col);
        }
    }
}
