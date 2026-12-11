using System;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

[DisallowMultipleComponent]
public sealed class SewingStationPreparation : MonoBehaviour
{
    [Header("Station Objects")]
    [SerializeField] private Transform spoolContainer;
    [SerializeField] private Transform spoolDesign;
    [SerializeField] private Transform spool;
    [SerializeField] private Transform spoolPin;
    [SerializeField] private GameObject threadString;
    [SerializeField] private Transform needleTip;

    [Header("Spool Placement")]
    [SerializeField, Min(0.03f)] private float socketRadius = 0.10f;
    [SerializeField, Min(0.01f)] private float snapDuration = 0.18f;

    private XRGrabInteractable spoolGrab;
    private Rigidbody spoolBody;
    [SerializeField, HideInInspector] private GameObject spoolPlacementGuide;
    private Vector3 spoolHomePosition;
    private Quaternion spoolHomeRotation;
    private bool spoolStepEnabled;
    private bool spoolInstalled;
    private bool assessmentPaused;
    private float snapStartedAt;
    private Vector3 snapFromPosition;
    private Quaternion snapFromRotation;

    public event Action SpoolInstalled;
    public bool IsSpoolInstalled => spoolInstalled;
    public Transform SpoolContainer => spoolContainer;
    public Transform Spool => spool;
    public Transform SpoolPin => spoolPin;
    public GameObject ThreadString => threadString;

    public void Configure(
        Transform container,
        Transform spoolObject,
        Transform pin,
        GameObject thread,
        Transform needleContact,
        Transform decorativeSpool = null)
    {
        spoolContainer = container;
        spoolDesign = decorativeSpool;
        spool = spoolObject;
        spoolPin = pin;
        threadString = thread;
        needleTip = needleContact;
        CacheSpoolComponents();
        EnsureSpoolPlacementGuide();
    }

    private void Awake()
    {
        CacheSpoolComponents();
        EnsureSpoolPlacementGuide();
        ResetStation();
    }

    private void Update()
    {
        UpdateThread();
        if (!spoolStepEnabled || spoolInstalled || spool == null || spoolPin == null)
            return;

        TryInstallSpool();
    }

    private void LateUpdate()
    {
        if (!spoolInstalled || spool == null || spoolPin == null)
            return;

        float t = snapDuration <= 0f
            ? 1f
            : Mathf.Clamp01((Time.time - snapStartedAt) / snapDuration);
        float smooth = t * t * (3f - 2f * t);
        Transform target = SpoolTarget;
        if (target == null) return;
        spool.SetPositionAndRotation(
            Vector3.Lerp(snapFromPosition, target.position, smooth),
            Quaternion.Slerp(snapFromRotation, target.rotation, smooth));
    }

    public void ResetStation()
    {
        CacheSpoolComponents();
        spoolStepEnabled = false;
        spoolInstalled = false;
        assessmentPaused = false;
        if (threadString != null) threadString.SetActive(false);
        if (spool == null) return;

        if (spoolHomePosition == Vector3.zero)
        {
            spoolHomePosition = spool.position;
            spoolHomeRotation = spool.rotation;
        }
        spool.SetPositionAndRotation(spoolHomePosition, spoolHomeRotation);
        spool.gameObject.SetActive(true);
        if (spoolDesign != null) spoolDesign.gameObject.SetActive(false);
        if (spoolGrab != null) spoolGrab.enabled = false;
        if (spoolPlacementGuide != null) spoolPlacementGuide.SetActive(false);
        if (spoolBody != null)
        {
            if (!spoolBody.isKinematic)
            {
                spoolBody.linearVelocity = Vector3.zero;
                spoolBody.angularVelocity = Vector3.zero;
            }
            spoolBody.isKinematic = true;
            spoolBody.useGravity = false;
        }
    }

    public void EnableSpoolStep()
    {
        spoolStepEnabled = true;
        ProvideSpool();
        if (spoolPlacementGuide != null) spoolPlacementGuide.SetActive(true);
        WorkshopUnguidedAssist.SetGuide(spoolPlacementGuide, true);
    }

    public bool TryInstallSpool()
    {
        if (assessmentPaused || !spoolStepEnabled || spoolInstalled || spool == null || spoolPin == null)
            return false;
        if (spoolGrab != null && spoolGrab.isSelected) return false;
        Transform target = SpoolTarget;
        if (target == null || Vector3.Distance(spool.position, target.position) > socketRadius) return false;
        InstallSpool();
        return true;
    }

    internal void SetAssessmentPaused(bool paused) => assessmentPaused = paused;

    public void HideGuides()
    {
        if (spoolPlacementGuide != null) spoolPlacementGuide.SetActive(false);
    }

    private void OnSpoolReleased(SelectExitEventArgs args)
    {
        if (TryInstallSpool()) return;
        ReturnSpoolToContainer();
    }

    private void ProvideSpool()
    {
        if (!spoolStepEnabled || spool == null || spoolInstalled) return;
        if (spoolDesign != null) spoolDesign.gameObject.SetActive(false);
        spool.gameObject.SetActive(true);
        spool.SetPositionAndRotation(spoolHomePosition, spoolHomeRotation);
        if (spoolGrab != null) spoolGrab.enabled = true;
        if (spoolBody != null)
        {
            spoolBody.isKinematic = true;
            spoolBody.useGravity = false;
        }
    }

    private void ReturnSpoolToContainer()
    {
        if (spool == null || spoolInstalled) return;
        if (spoolBody != null && !spoolBody.isKinematic)
        {
            spoolBody.linearVelocity = Vector3.zero;
            spoolBody.angularVelocity = Vector3.zero;
            spoolBody.isKinematic = true;
        }
        spool.SetPositionAndRotation(spoolHomePosition, spoolHomeRotation);
    }

    private void InstallSpool()
    {
        spoolInstalled = true;
        spoolStepEnabled = false;
        snapStartedAt = Time.time;
        snapFromPosition = spool.position;
        snapFromRotation = spool.rotation;
        if (spoolGrab != null) spoolGrab.enabled = false;
        if (spoolBody != null)
        {
            if (!spoolBody.isKinematic)
            {
                spoolBody.linearVelocity = Vector3.zero;
                spoolBody.angularVelocity = Vector3.zero;
            }
            spoolBody.isKinematic = true;
            spoolBody.useGravity = false;
        }
        if (threadString != null) threadString.SetActive(true);
        if (spoolPlacementGuide != null) spoolPlacementGuide.SetActive(false);
        SpoolInstalled?.Invoke();
    }

    private void CacheSpoolComponents()
    {
        if (spool == null) return;
        spoolGrab = spool.GetComponent<XRGrabInteractable>();
        if (spoolGrab == null) spoolGrab = spool.gameObject.AddComponent<XRGrabInteractable>();
        spoolBody = spool.GetComponent<Rigidbody>();
        if (spoolBody == null) spoolBody = spool.gameObject.AddComponent<Rigidbody>();
        if (spool.GetComponent<Collider>() == null)
        {
            BoxCollider box = spool.gameObject.AddComponent<BoxCollider>();
            MeshFilter filter = spool.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null)
            {
                box.center = filter.sharedMesh.bounds.center;
                box.size = filter.sharedMesh.bounds.size;
            }
        }
        spoolGrab.movementType = XRBaseInteractable.MovementType.Kinematic;
        spoolGrab.throwOnDetach = false;
        spoolGrab.useDynamicAttach = true;
        if (spoolGrab != null)
        {
            spoolGrab.selectExited.RemoveListener(OnSpoolReleased);
            spoolGrab.selectExited.AddListener(OnSpoolReleased);
        }
        if (spoolHomePosition == Vector3.zero)
        {
            spoolHomePosition = spool.position;
            spoolHomeRotation = spool.rotation;
        }
    }

    private void EnsureSpoolPlacementGuide()
    {
        if (spoolPlacementGuide == null && spool != null && spool.parent != null)
        {
            Transform existing = spool.parent.Find("Spool Mesh Placement Guide");
            if (existing != null) spoolPlacementGuide = existing.gameObject;
        }
        if (spool == null || spoolPin == null) return;
        Transform guideSource = spoolDesign != null ? spoolDesign : spool;
        MeshFilter sourceFilter = guideSource.GetComponent<MeshFilter>();
        if (sourceFilter == null || sourceFilter.sharedMesh == null) return;
        GameObject guide = spoolPlacementGuide;
        if (guide == null)
        {
            guide = new GameObject("Spool Mesh Placement Guide");
            guide.transform.SetPositionAndRotation(guideSource.position, guideSource.rotation);
            guide.transform.localScale = guideSource.lossyScale * 1.025f;
            guide.transform.SetParent(transform, true);
        }
        else
        {
            guide.transform.SetPositionAndRotation(guideSource.position, guideSource.rotation);
            Vector3 parentScale = transform.lossyScale;
            Vector3 sourceScale = guideSource.lossyScale;
            guide.transform.localScale = new Vector3(
                sourceScale.x / Mathf.Max(0.0001f, Mathf.Abs(parentScale.x)),
                sourceScale.y / Mathf.Max(0.0001f, Mathf.Abs(parentScale.y)),
                sourceScale.z / Mathf.Max(0.0001f, Mathf.Abs(parentScale.z))) * 1.025f;
        }
        MeshFilter guideFilter = guide.GetComponent<MeshFilter>();
        if (guideFilter == null) guideFilter = guide.AddComponent<MeshFilter>();
        guideFilter.sharedMesh = sourceFilter.sharedMesh;
        MeshRenderer guideRenderer = guide.GetComponent<MeshRenderer>();
        if (guideRenderer == null) guideRenderer = guide.AddComponent<MeshRenderer>();
        Shader shader = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default");
        Material material = new(shader);
        guideRenderer.sharedMaterial = material;
        GluingPatternSlot.SetGuideColor(guideRenderer, new Color(0.12f, 1f, 0.28f, 0.42f));
        spoolPlacementGuide = guide;
        spoolPlacementGuide.SetActive(false);
    }

    private Transform SpoolTarget => spoolDesign != null ? spoolDesign : spoolPin;

    private void UpdateThread()
    {
        if (!spoolInstalled || threadString == null || spoolPin == null || needleTip == null)
            return;
        LineRenderer line = threadString.GetComponent<LineRenderer>();
        if (line == null) return;
        line.useWorldSpace = true;
        line.positionCount = 3;
        Vector3 start = spool.position + Vector3.up * 0.06f;
        Vector3 end = needleTip.position;
        line.SetPosition(0, start);
        line.SetPosition(1, new Vector3(end.x, start.y + 0.12f, end.z));
        line.SetPosition(2, end);
    }
}
