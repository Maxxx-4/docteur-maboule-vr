using System.Collections.Generic;
using Unity.XR.CoreUtils;
using UnityEngine;
using UnityEngine.XR.Hands;
using UnityEngine.UI;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

/// <summary>
/// Jouer à la pince SANS manettes (Meta Quest, hand tracking). Option « pince virtuelle attachée à la main » :
/// la pince suit la main (placée au niveau de la paume, pointe vers l'avant) et se ferme quand on PINCE
/// pouce + index ; elle s'ouvre quand on écarte les doigts. La saisie de l'objet reste faite par PinceGrabber.
///
/// - Aucun réglage de scène : ce composant se crée tout seul au lancement du jeu (voir Bootstrap) et cherche la pince.
/// - Dès qu'une main est suivie, la pince passe en « mode mains » (XRGrabInteractable désactivé).
///   Si les mains ne sont plus suivies depuis un moment (manettes reprises), tout revient au mode manettes.
/// - Sans hand tracking (simulateur XR, éditeur), il ne fait rien : le jeu marche comme avant.
/// - Les boutons des panneaux (LANCER, TABLE +/-, REJOUER) s'appuient du bout de l'index (une petite bille
///   marque le bout de chaque index). En fin de partie, un bouton REJOUER apparaît devant le joueur.
/// - On peut aussi viser un bouton DE LOIN : un rayon sort de chaque main (de l'épaule vers la main, comme sur
///   le menu du Quest). On vise le bouton, puis on pince pouce + index pour cliquer.
/// </summary>
[DefaultExecutionOrder(-50)]
public class HandTrackedPince : MonoBehaviour
{
    public enum Hand { Right, Left }

    [Header("Références (trouvées toutes seules si vides)")]
    [SerializeField] PinceGrabber pince;

    [Header("Main")]
    [Tooltip("Main qui tient la pince. Si elle n'est pas suivie, l'autre main est utilisée.")]
    [SerializeField] Hand preferredHand = Hand.Right;

    [Header("Pincement (pouce + index)")]
    [Tooltip("Distance (m) entre les bouts du pouce et de l'index en dessous de laquelle la pince se ferme.")]
    [SerializeField] float pinchCloseDistance = 0.022f;
    [Tooltip("Distance (m) au-dessus de laquelle la pince s'ouvre (plus grande que la fermeture : évite de claquer).")]
    [SerializeField] float pinchOpenDistance = 0.038f;

    [Header("Placement de la pince dans la main")]
    [Tooltip("Où la pince est tenue, dans le repère de la main (x = côté, y = normale de la paume, z = vers les doigts), en m.")]
    [SerializeField] Vector3 holdPointInPalm = new Vector3(0f, 0f, 0.06f);
    [Tooltip("Point de la pince (repère de la pince, z = vers la pointe) qui est tenu entre les doigts.")]
    [SerializeField] Vector3 pinceGripPoint = new Vector3(0f, 0f, 0.06f);
    [Tooltip("Inclinaison de la pince vers le bas (degrés), comme un stylo tenu à la main.")]
    [SerializeField] float pitchDegrees = 0f;

    [Header("Lissage et pertes de suivi")]
    [Tooltip("Plus c'est grand, plus la pince colle à la main (moins de lissage, plus de tremblement).")]
    [SerializeField] float positionFollow = 30f;
    [SerializeField] float rotationFollow = 20f;
    [Tooltip("Si la main n'est plus vue, on garde l'état de la pince ce temps (s) avant de l'ouvrir.")]
    [SerializeField] float trackingLostGrace = 0.4f;
    [Tooltip("Si aucune main n'est vue depuis ce temps (s), on repasse en mode manettes.")]
    [SerializeField] float backToControllersDelay = 1.5f;

    [Header("Boutons au doigt")]
    [Tooltip("Distance (m) entre le bout de l'index et un bouton pour l'appuyer.")]
    [SerializeField] float pokeDistance = 0.015f;

    [Header("Rayon pour viser les boutons de loin")]
    [Tooltip("Portée du rayon (m).")]
    [SerializeField] float rayMaxDistance = 4f;
    [Tooltip("Pendant la partie, le rayon ne s'affiche que s'il vise un bouton (pour ne pas gêner l'opération).")]
    [SerializeField] bool hideRayWhilePlaying = true;

    static readonly List<XRHandSubsystem> subsystems = new List<XRHandSubsystem>();

    XRHandSubsystem subsystem;
    XROrigin origin;
    XRGrabInteractable grab;
    Rigidbody pinceBody;
    bool bodyWasKinematic;

    bool handMode;
    bool pinching;
    bool hasPose;
    float lastTrackedTime = -999f;
    float nextSearchTime;
    Vector3 axisInPalm = Vector3.up;

    // boutons au doigt
    readonly List<Button> buttons = new List<Button>();
    float nextButtonScan;
    readonly Button[] touching = new Button[2];   // bouton sous chaque index (0 = gauche, 1 = droite)
    float pokeCooldownUntil;
    Transform[] tipMarkers = new Transform[2];
    readonly Transform[] rayLines = new Transform[2];   // rayon de chaque main (0 = gauche, 1 = droite)
    readonly Transform[] rayDots = new Transform[2];    // point visé
    readonly bool[] rayPinch = new bool[2];             // pincement de chaque main pour cliquer
    GameObject replayPanel;   // axe de fermeture (pouce -> index) dans le repère de la main, mémorisé quand les doigts sont écartés

    /// <summary>Crée le composant automatiquement : pas besoin de modifier la scène.</summary>
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Bootstrap()
    {
        if (FindFirstObjectByType<HandTrackedPince>() != null) return;
        var go = new GameObject("HandTrackedPince (auto)");
        DontDestroyOnLoad(go);
        go.AddComponent<HandTrackedPince>();
        RulesPanel.ExtraControlsLine =
            "Sans manettes : pince pouce + index pour attraper, appuie sur les boutons avec l'index.";
    }

    void LateUpdate()
    {
        // (re)trouver ce dont on a besoin, par ex. après un rechargement de scène
        if (pince == null)
        {
            if (handMode) { handMode = false; pinching = false; }
            if (Time.unscaledTime < nextSearchTime) return;
            nextSearchTime = Time.unscaledTime + 1f;
            pince = FindFirstObjectByType<PinceGrabber>();
            return;
        }
        if (origin == null) origin = FindFirstObjectByType<XROrigin>();
        if (origin == null) return;

        bool tracked = TryGetActiveHand(out XRHand hand);
        if (tracked)
        {
            lastTrackedTime = Time.unscaledTime;
            if (!handMode) EnterHandMode();
        }
        else if (handMode && Time.unscaledTime - lastTrackedTime > backToControllersDelay)
        {
            ExitHandMode();
        }
        if (!handMode) { ShowTipMarkers(false); HideRay(0); HideRay(1); return; }

        UpdateFingerButtons();
        UpdateHandRays();
        UpdateReplayPanel();

        if (tracked)
        {
            UpdatePose(hand);
            UpdatePinch(hand);
        }
        else if (pinching && Time.unscaledTime - lastTrackedTime > trackingLostGrace)
        {
            SetPinch(false);   // main perdue trop longtemps : on lâche
        }
    }

    void OnDisable()
    {
        if (handMode) ExitHandMode();
    }

    // ---------- mode mains / manettes ----------

    void EnterHandMode()
    {
        handMode = true;
        hasPose = false;
        grab = pince.GetComponent<XRGrabInteractable>();
        if (grab != null) grab.enabled = false;   // les manettes ne la saisissent plus ; on la pilote nous-mêmes
        pinceBody = pince.GetComponent<Rigidbody>();
        if (pinceBody != null) { bodyWasKinematic = pinceBody.isKinematic; pinceBody.isKinematic = true; }
    }

    void ExitHandMode()
    {
        handMode = false;
        SetPinch(false);
        ShowTipMarkers(false);
        HideRay(0); HideRay(1);
        if (replayPanel != null) Destroy(replayPanel);
        if (pince == null) return;
        if (grab != null) grab.enabled = true;
        if (pinceBody != null) pinceBody.isKinematic = bodyWasKinematic;
    }

    // ---------- lecture de la main ----------

    bool TryGetActiveHand(out XRHand hand)
    {
        hand = default;
        if (subsystem == null || !subsystem.running)
        {
            subsystem = null;
            if (Time.unscaledTime < nextSearchTime) return false;
            nextSearchTime = Time.unscaledTime + 1f;
            subsystems.Clear();
            SubsystemManager.GetSubsystems(subsystems);
            foreach (XRHandSubsystem s in subsystems) if (s.running) { subsystem = s; break; }
            if (subsystem == null) return false;
        }

        XRHand preferred = preferredHand == Hand.Right ? subsystem.rightHand : subsystem.leftHand;
        XRHand other = preferredHand == Hand.Right ? subsystem.leftHand : subsystem.rightHand;
        if (preferred.isTracked) { hand = preferred; return true; }
        if (other.isTracked) { hand = other; return true; }
        return false;
    }

    // position monde d'une articulation (les poses de XR Hands sont dans l'espace de l'XR Origin)
    bool TryJoint(XRHand hand, XRHandJointID id, out Vector3 worldPos)
    {
        worldPos = default;
        if (!hand.GetJoint(id).TryGetPose(out Pose pose)) return false;
        Transform space = origin.TrackablesParent != null ? origin.TrackablesParent : origin.Origin.transform;
        worldPos = space.TransformPoint(pose.position);
        return true;
    }

    void UpdatePose(XRHand hand)
    {
        if (!TryJoint(hand, XRHandJointID.Palm, out Vector3 palm) ||
            !TryJoint(hand, XRHandJointID.Wrist, out Vector3 wrist) ||
            !TryJoint(hand, XRHandJointID.MiddleProximal, out Vector3 middle) ||
            !TryJoint(hand, XRHandJointID.IndexProximal, out Vector3 indexBase) ||
            !TryJoint(hand, XRHandJointID.LittleProximal, out Vector3 littleBase) ||
            !TryJoint(hand, XRHandJointID.ThumbTip, out Vector3 thumbTip) ||
            !TryJoint(hand, XRHandJointID.IndexTip, out Vector3 indexTip))
            return;

        // repère de la main construit à partir des positions (indépendant des conventions d'axes des poses)
        Vector3 forward = (middle - wrist).normalized;                               // vers les doigts
        Vector3 normal = Vector3.Cross(forward, indexBase - littleBase).normalized;   // normale de la paume
        if (forward.sqrMagnitude < 0.5f || normal.sqrMagnitude < 0.5f) return;
        Quaternion frame = Quaternion.LookRotation(forward, normal);

        // axe de fermeture de la pince = direction pouce -> index, mémorisée tant que les doigts sont écartés
        // (une fois pincés, les deux bouts se touchent et la direction n'est plus fiable : on garde la dernière)
        Vector3 thumbToIndex = indexTip - thumbTip;
        if (thumbToIndex.magnitude > 0.03f)
            axisInPalm = Vector3.Slerp(axisInPalm, Quaternion.Inverse(frame) * thumbToIndex.normalized, 0.3f).normalized;

        Vector3 axis = Vector3.ProjectOnPlane(frame * axisInPalm, forward);
        if (axis.sqrMagnitude < 0.01f) axis = frame * Vector3.right;
        axis.Normalize();
        Vector3 up = Vector3.Cross(forward, axis);   // avec x = axis et z = forward : y = z × x

        Quaternion targetRot = Quaternion.LookRotation(forward, up) * Quaternion.Euler(pitchDegrees, 0f, 0f);
        Vector3 holdWorld = palm + frame * holdPointInPalm;
        Vector3 targetPos = holdWorld - targetRot * (pinceGripPoint * TableRig.SceneScale);   // pince réduite avec la scène

        Transform t = pince.transform;
        if (!hasPose)
        {
            t.SetPositionAndRotation(targetPos, targetRot);
            hasPose = true;
        }
        else
        {
            float kp = 1f - Mathf.Exp(-positionFollow * Time.deltaTime);
            float kr = 1f - Mathf.Exp(-rotationFollow * Time.deltaTime);
            t.SetPositionAndRotation(
                Vector3.Lerp(t.position, targetPos, kp),
                Quaternion.Slerp(t.rotation, targetRot, kr));
        }
    }

    void UpdatePinch(XRHand hand)
    {
        if (!TryJoint(hand, XRHandJointID.ThumbTip, out Vector3 thumbTip) ||
            !TryJoint(hand, XRHandJointID.IndexTip, out Vector3 indexTip))
            return;

        float d = Vector3.Distance(thumbTip, indexTip);
        if (!pinching && d < pinchCloseDistance) SetPinch(true);
        else if (pinching && d > pinchOpenDistance) SetPinch(false);
    }

    void SetPinch(bool value)
    {
        if (pinching == value) return;
        pinching = value;
        if (pince != null) pince.SetClosed(value);
    }

    // ---------- boutons au doigt ----------

    void UpdateFingerButtons()
    {
        if (subsystem == null) return;
        if (Time.unscaledTime > nextButtonScan)
        {
            nextButtonScan = Time.unscaledTime + 0.5f;
            buttons.Clear();
            buttons.AddRange(FindObjectsByType<Button>(FindObjectsSortMode.None));
        }

        for (int h = 0; h < 2; h++)
        {
            XRHand hand = h == 0 ? subsystem.leftHand : subsystem.rightHand;
            Button now = null;
            Vector3 tip = default;
            if (hand.isTracked && TryJoint(hand, XRHandJointID.IndexTip, out tip))
            {
                PlaceTipMarker(h, tip);
                now = ButtonUnder(tip);
            }
            else if (tipMarkers[h] != null) tipMarkers[h].gameObject.SetActive(false);

            // appui = le doigt arrive sur un bouton (pas quand il y reste)
            if (now != null && now != touching[h] && Time.unscaledTime > pokeCooldownUntil)
            {
                pokeCooldownUntil = Time.unscaledTime + 0.6f;
                now.onClick.Invoke();
            }
            touching[h] = now;
        }
    }

    Button ButtonUnder(Vector3 tip)
    {
        foreach (Button b in buttons)
        {
            if (b == null || !b.isActiveAndEnabled || !b.interactable) continue;
            var rt = b.transform as RectTransform;
            if (rt == null) continue;
            Canvas canvas = b.GetComponentInParent<Canvas>();
            if (canvas == null || canvas.renderMode != RenderMode.WorldSpace) continue;

            Vector3 local = rt.InverseTransformPoint(tip);
            float depth = Mathf.Abs(local.z * rt.lossyScale.z);   // distance au plan du bouton (m)
            Rect r = rt.rect;
            r.xMin -= 10f; r.xMax += 10f; r.yMin -= 10f; r.yMax += 10f;   // petite marge
            if (depth <= pokeDistance && r.Contains(new Vector2(local.x, local.y))) return b;
        }
        return null;
    }

    void PlaceTipMarker(int h, Vector3 pos)
    {
        if (tipMarkers[h] == null)
        {
            GameObject m = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            m.name = h == 0 ? "Index gauche" : "Index droit";
            Destroy(m.GetComponent<Collider>());   // ne touche rien (ni les bords, ni les pièces)
            m.transform.localScale = Vector3.one * 0.012f;
            m.GetComponent<Renderer>().material.color = new Color(0.4f, 0.85f, 1f);
            DontDestroyOnLoad(m);
            tipMarkers[h] = m.transform;
        }
        tipMarkers[h].gameObject.SetActive(true);
        tipMarkers[h].position = pos;
    }

    void ShowTipMarkers(bool show)
    {
        foreach (Transform m in tipMarkers) if (m != null) m.gameObject.SetActive(show);
    }

    // ---------- rayon pour viser les boutons de loin ----------

    void UpdateHandRays()
    {
        if (subsystem == null) return;
        Camera cam = Camera.main;
        if (cam == null) return;
        GameManager gm = GameManager.Instance;
        bool playing = gm != null && gm.CurrentState == GameManager.State.Playing;

        Vector3 right = cam.transform.right; right.y = 0f;
        if (right.sqrMagnitude < 0.001f) right = Vector3.right;
        right.Normalize();

        for (int h = 0; h < 2; h++)
        {
            XRHand hand = h == 0 ? subsystem.leftHand : subsystem.rightHand;
            if (!hand.isTracked ||
                !TryJoint(hand, XRHandJointID.IndexProximal, out Vector3 indexBase) ||
                !TryJoint(hand, XRHandJointID.ThumbProximal, out Vector3 thumbBase) ||
                !TryJoint(hand, XRHandJointID.ThumbTip, out Vector3 thumbTip) ||
                !TryJoint(hand, XRHandJointID.IndexTip, out Vector3 indexTip))
            {
                HideRay(h);
                rayPinch[h] = false;
                continue;
            }

            // le rayon part entre le pouce et l'index, dans la direction épaule -> main
            Vector3 start = (indexBase + thumbBase) * 0.5f;
            Vector3 shoulder = cam.transform.position + Vector3.down * 0.15f + right * (h == 0 ? -0.18f : 0.18f);
            Vector3 dir = start - shoulder;
            if (dir.sqrMagnitude < 0.0001f) { HideRay(h); continue; }
            dir.Normalize();

            Button hit = ButtonOnRay(start, dir, out Vector3 hitPoint);
            if (hit != null) DrawRay(h, start, hitPoint, true);
            else if (!playing || !hideRayWhilePlaying) DrawRay(h, start, start + dir * 0.6f, false);
            else HideRay(h);

            // clic = on pince pouce + index pendant que le rayon vise un bouton
            float d = Vector3.Distance(thumbTip, indexTip);
            bool was = rayPinch[h];
            if (!was && d < pinchCloseDistance) rayPinch[h] = true;
            else if (was && d > pinchOpenDistance) rayPinch[h] = false;
            if (!was && rayPinch[h] && hit != null && Time.unscaledTime > pokeCooldownUntil)
            {
                pokeCooldownUntil = Time.unscaledTime + 0.6f;
                hit.onClick.Invoke();
            }
        }
    }

    Button ButtonOnRay(Vector3 start, Vector3 dir, out Vector3 hitPoint)
    {
        hitPoint = default;
        Button best = null;
        float bestT = rayMaxDistance;
        foreach (Button b in buttons)
        {
            if (b == null || !b.isActiveAndEnabled || !b.interactable) continue;
            var rt = b.transform as RectTransform;
            if (rt == null) continue;
            Canvas canvas = b.GetComponentInParent<Canvas>();
            if (canvas == null || canvas.renderMode != RenderMode.WorldSpace) continue;

            Vector3 n = rt.forward;
            float denom = Vector3.Dot(dir, n);
            if (Mathf.Abs(denom) < 0.0001f) continue;
            float t = Vector3.Dot(rt.position - start, n) / denom;
            if (t < 0f || t > bestT) continue;
            Vector3 p = start + dir * t;
            Vector3 local = rt.InverseTransformPoint(p);
            if (!rt.rect.Contains(new Vector2(local.x, local.y))) continue;
            best = b; bestT = t; hitPoint = p;
        }
        return best;
    }

    void DrawRay(int h, Vector3 from, Vector3 to, bool onButton)
    {
        if (rayLines[h] == null)
        {
            rayLines[h] = MakeRayPart(PrimitiveType.Cylinder, h == 0 ? "Rayon main gauche" : "Rayon main droite");
            rayDots[h] = MakeRayPart(PrimitiveType.Sphere, "Point visé");
            rayDots[h].localScale = Vector3.one * 0.015f;
        }
        Vector3 v = to - from;
        float len = v.magnitude;
        rayLines[h].gameObject.SetActive(true);
        rayLines[h].position = from + v * 0.5f;
        rayLines[h].rotation = Quaternion.FromToRotation(Vector3.up, v);
        rayLines[h].localScale = new Vector3(0.003f, len * 0.5f, 0.003f);   // un cylindre fait 2 m de haut
        Color c = onButton ? new Color(1f, 0.8f, 0.15f) : new Color(0.4f, 0.85f, 1f);
        rayLines[h].GetComponent<Renderer>().material.color = c;
        rayDots[h].gameObject.SetActive(onButton);
        rayDots[h].position = to;
        rayDots[h].GetComponent<Renderer>().material.color = c;
    }

    Transform MakeRayPart(PrimitiveType type, string name)
    {
        GameObject g = GameObject.CreatePrimitive(type);
        g.name = name;
        Destroy(g.GetComponent<Collider>());   // ne touche rien (ni les bords, ni les pièces)
        DontDestroyOnLoad(g);
        return g.transform;
    }

    void HideRay(int h)
    {
        if (rayLines[h] != null) rayLines[h].gameObject.SetActive(false);
        if (rayDots[h] != null) rayDots[h].gameObject.SetActive(false);
    }

    // En fin de partie, le bouton REJOUER du tableau est trop loin pour le doigt : on en met une copie devant le joueur.
    void UpdateReplayPanel()
    {
        GameManager gm = GameManager.Instance;
        bool ended = gm != null && (gm.CurrentState == GameManager.State.Won || gm.CurrentState == GameManager.State.Lost);
        if (!ended) { if (replayPanel != null) Destroy(replayPanel); return; }
        if (replayPanel != null) return;

        ScoreboardUI board = FindFirstObjectByType<ScoreboardUI>();
        Button source = board != null ? board.GetComponentInChildren<Button>(true) : null;
        Camera cam = Camera.main;
        if (source == null || cam == null) return;

        replayPanel = new GameObject("Rejouer (mains)");
        var canvas = replayPanel.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.WorldSpace;
        canvas.worldCamera = cam;
        var panelRt = (RectTransform)replayPanel.transform;
        panelRt.sizeDelta = new Vector2(420f, 140f);
        replayPanel.transform.localScale = Vector3.one * 0.0006f;

        Button copy = Instantiate(source, replayPanel.transform);   // garde l'action REJOUER du tableau
        var rt = (RectTransform)copy.transform;
        rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.pivot = new Vector2(0.5f, 0.5f);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        rt.localRotation = Quaternion.identity; rt.localScale = Vector3.one;

        Transform head = cam.transform;
        Vector3 forward = head.forward; forward.y = 0f;
        if (forward.sqrMagnitude < 0.01f) forward = Vector3.forward;
        Vector3 pos = head.position + forward.normalized * 0.45f + Vector3.down * 0.25f;
        replayPanel.transform.SetPositionAndRotation(pos, Quaternion.LookRotation(pos - head.position, Vector3.up));
    }
}
