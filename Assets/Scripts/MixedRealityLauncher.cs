using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;
using UnityEngine.XR.ARSubsystems;

/// <summary>
/// Quand on appuie sur LANCER (ou Rejouer), la partie passe en RÉALITÉ MIXTE sur le Quest :
/// - le passthrough s'allume (on voit sa vraie pièce), le décor virtuel (le sol) est caché ;
/// - la table est replacée juste devant le joueur, là où il se tient.
/// Sans casque (simulateur XR dans l'éditeur), rien ne change : le jeu reste en VR.
/// À placer une fois dans la scène (sur le GameManager par exemple).
/// </summary>
public class MixedRealityLauncher : MonoBehaviour
{
    [Tooltip("Passer en réalité mixte (passthrough) au lancement de la partie.")]
    [SerializeField] bool mixedRealityOnLaunch = true;
    [Tooltip("Replacer la table devant le joueur au lancement de la partie.")]
    [SerializeField] bool placeTableInFront = true;
    [Tooltip("Objets du décor virtuel cachés en réalité mixte. Vide : l'objet « Sol » (son collider reste actif).")]
    [SerializeField] List<Renderer> hideInMixedReality = new List<Renderer>();

    [Tooltip("Affiche l'état du passthrough en texte devant la caméra (pour diagnostiquer sur le casque).")]
    [SerializeField] bool showDebugText = false;

    XROrigin origin;
    TextMesh debugText;
    readonly List<string> debugLines = new List<string>();
    Vector3 standSpot;       // où se tient le joueur dans la scène (position de l'XR Origin)
    Vector3 tableCenter;

    void Awake()
    {
        GameManager.GameStarted += OnGameStarted;
        origin = FindFirstObjectByType<XROrigin>();
        if (origin != null) standSpot = origin.transform.position;
        TableRig table = FindFirstObjectByType<TableRig>();
        tableCenter = table != null ? table.transform.position : Vector3.zero;

        if (hideInMixedReality.Count == 0)
        {
            GameObject floor = GameObject.Find("Sol");
            if (floor != null && floor.TryGetComponent(out Renderer r)) hideInMixedReality.Add(r);
        }
    }

    void OnDestroy()
    {
        GameManager.GameStarted -= OnGameStarted;
    }

    void OnGameStarted()
    {
        if (!IsHeadsetRunning()) return;   // simulateur / éditeur sans casque : on reste en VR
        StartCoroutine(Launch());
    }

    // XRSettings.isDeviceActive est souvent faux avec OpenXR : on vérifie plutôt qu'un affichage XR tourne
    static bool IsHeadsetRunning()
    {
        var displays = new List<XRDisplaySubsystem>();
        SubsystemManager.GetSubsystems(displays);
        foreach (var d in displays)
            if (d.running) return true;
        return false;
    }

    IEnumerator Launch()
    {
        Debug.Log("[MR] Partie lancée, casque XR détecté");
        // laisse au casque le temps de donner la position de la tête (utile juste après un Rejouer)
        yield return null;
        yield return null;
        if (placeTableInFront) PlaceTableInFront();
        if (mixedRealityOnLaunch) yield return EnablePassthrough();
    }

    /// <summary>
    /// Déplace l'XR Origin pour que le joueur se retrouve à sa place, face à la table :
    /// la table virtuelle apparaît donc juste devant lui dans sa vraie pièce.
    /// </summary>
    void PlaceTableInFront()
    {
        if (origin == null || origin.Camera == null) return;
        Transform rig = origin.transform;
        Transform head = origin.Camera.transform;

        // 1) tourner autour de la tête pour qu'elle regarde la table
        Vector3 wanted = tableCenter - standSpot; wanted.y = 0f;
        Vector3 looking = head.forward; looking.y = 0f;
        if (wanted.sqrMagnitude > 0.001f && looking.sqrMagnitude > 0.001f)
            rig.RotateAround(head.position, Vector3.up, Vector3.SignedAngle(looking, wanted, Vector3.up));

        // 2) glisser (à l'horizontale) pour que la tête soit à la place prévue
        Vector3 shift = standSpot - head.position; shift.y = 0f;
        rig.position += shift;
    }

    IEnumerator EnablePassthrough()
    {
        Camera cam = origin != null ? origin.Camera : Camera.main;
        if (cam == null) { Say("[MR] Aucune caméra trouvée"); yield break; }
        CreateDebugText(cam);
        var descriptors = new List<XRCameraSubsystemDescriptor>();
        SubsystemManager.GetSubsystemDescriptors(descriptors);
        Say("[MR] Sous-systèmes caméra AR disponibles : " + descriptors.Count);

        // 1) AR Foundation : d'abord la session...
        ARSession session = FindFirstObjectByType<ARSession>();
        if (session == null)
        {
            var go = new GameObject("AR Session");
            DontDestroyOnLoad(go);
            session = go.AddComponent<ARSession>();
            Say("[MR] AR Session créée");
        }
        for (int i = 0; i < 10; i++) yield return null;   // on laisse la session démarrer
        Say("[MR] État AR Session : " + ARSession.state);

        // 2) ...puis le gestionnaire de caméra (= passthrough sur le Quest)
        ARCameraManager cameraManager = cam.GetComponent<ARCameraManager>();
        if (cameraManager == null) cameraManager = cam.gameObject.AddComponent<ARCameraManager>();
        cameraManager.enabled = true;
        yield return null;
        Say("[MR] ARCameraManager activé, sous-système : " +
                  (cameraManager.subsystem != null ? "running=" + cameraManager.subsystem.running : "AUCUN (passthrough indisponible)"));

        // fond transparent : la vidéo du passthrough apparaît derrière les objets virtuels
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.allowHDR = false;   // le fond transparent doit garder son alpha
        RenderSettings.fog = false;

        foreach (Renderer r in hideInMixedReality)
            if (r != null) r.enabled = false;
        Say("[MR] Fond transparent réglé, décor virtuel caché");
        // état en direct pendant 30 s
        for (int i = 0; i < 60; i++)
        {
            yield return new WaitForSeconds(0.5f);
            string sub = cameraManager.subsystem != null ? ("running=" + cameraManager.subsystem.running) : "AUCUN";
            Refresh("Session: " + ARSession.state + " | Caméra: " + sub + " | alpha fond: " + cam.backgroundColor.a);
        }
    }

    void Say(string msg)
    {
        Debug.Log(msg);
        debugLines.Add(msg);
        Refresh(null);
    }

    void CreateDebugText(Camera cam)
    {
        if (!showDebugText || debugText != null) return;
        var go = new GameObject("MR_Debug");
        go.transform.SetParent(cam.transform, false);
        go.transform.localPosition = new Vector3(0f, -0.12f, 0.8f);
        debugText = go.AddComponent<TextMesh>();
        debugText.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        go.GetComponent<MeshRenderer>().sharedMaterial = debugText.font.material;
        debugText.characterSize = 0.006f;
        debugText.fontSize = 60;
        debugText.anchor = TextAnchor.UpperCenter;
        debugText.alignment = TextAlignment.Center;
        debugText.color = Color.yellow;
    }

    void Refresh(string live)
    {
        if (debugText == null) return;
        string s = string.Join("\n", debugLines);
        if (live != null) s += "\n" + live;
        debugText.text = s;
    }
}
