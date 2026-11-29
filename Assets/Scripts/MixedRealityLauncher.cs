using System.Collections;
using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR;
using UnityEngine.XR.ARFoundation;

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

    XROrigin origin;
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
        if (!XRSettings.isDeviceActive) return;   // simulateur / éditeur sans casque : on reste en VR
        StartCoroutine(Launch());
    }

    IEnumerator Launch()
    {
        // laisse au casque le temps de donner la position de la tête (utile juste après un Rejouer)
        yield return null;
        yield return null;
        if (placeTableInFront) PlaceTableInFront();
        if (mixedRealityOnLaunch) EnablePassthrough();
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

    void EnablePassthrough()
    {
        Camera cam = origin != null ? origin.Camera : Camera.main;
        if (cam == null) return;

        // AR Foundation : une session + le gestionnaire de caméra (= passthrough sur le Quest)
        if (FindFirstObjectByType<ARSession>() == null)
        {
            var session = new GameObject("AR Session");
            DontDestroyOnLoad(session);
            session.AddComponent<ARSession>();
        }
        ARCameraManager cameraManager = cam.GetComponent<ARCameraManager>();
        if (cameraManager == null) cameraManager = cam.gameObject.AddComponent<ARCameraManager>();
        cameraManager.enabled = true;

        // fond transparent : la vidéo du passthrough apparaît derrière les objets virtuels
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = new Color(0f, 0f, 0f, 0f);
        cam.allowHDR = false;   // le fond transparent doit garder son alpha
        RenderSettings.fog = false;

        foreach (Renderer r in hideInMixedReality)
            if (r != null) r.enabled = false;
    }
}
