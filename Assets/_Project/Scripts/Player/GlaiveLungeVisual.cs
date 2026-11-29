using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

// Render-only pieces. The original projectile remains responsible for every hit.
internal sealed class GlaiveLungeVisual
{
    private readonly List<MeshRenderer> hidden = new List<MeshRenderer>();
    private readonly Dictionary<SkinnedMeshRenderer, Material[]> skins = new Dictionary<SkinnedMeshRenderer, Material[]>();
    private readonly Dictionary<Transform, Quaternion> originalPose = new Dictionary<Transform, Quaternion>();
    private readonly Dictionary<string, Transform> rig = new Dictionary<string, Transform>();
    private readonly List<(Mesh mesh, Matrix4x4 local)> echoes = new List<(Mesh, Matrix4x4)>();
    private readonly Transform player;
    private readonly Transform hand;
    private GameObject dagger;
    private Vector3 bladeAxis;
    private Material energy;
    private Material ghost;
    private Vector3 start;
    private bool lunging;

    public GlaiveLungeVisual(Transform player, Transform hand, BoomerangWeapon weapon)
    {
        this.player = player;
        this.hand = hand;
        foreach (Transform bone in player.GetComponentsInChildren<Transform>(true))
        {
            string name = bone.name.Replace("mixamorig:", "").Replace("mixamorig", "");
            if (!rig.ContainsKey(name)) rig.Add(name, bone);
        }
        if (!hand || !weapon.modelRoot || !weapon.piramideSuperior) return;
        dagger = new GameObject("Glaive - adaga");
        var model = weapon.modelRoot;
        dagger.transform.SetPositionAndRotation(model.position, model.rotation);
        dagger.transform.localScale = model.lossyScale;
        Vector3 grip = weapon.anelCentral ? weapon.anelCentral.position : model.position;
        Vector3 tip = weapon.piramideInferior ? weapon.piramideInferior.position : grip - model.up;
        var lowerMesh = weapon.piramideInferior ? weapon.piramideInferior.GetComponentInChildren<MeshRenderer>() : null;
        if (lowerMesh) tip = lowerMesh.bounds.center;
        var ring = weapon.anelCentral ? weapon.anelCentral.GetComponentInChildren<MeshRenderer>() : null;
        if (ring) grip = ring.bounds.center;
        bladeAxis = Quaternion.Inverse(model.rotation) * (tip - grip).normalized;
        if (bladeAxis.sqrMagnitude < 0.1f) bladeAxis = Vector3.down;
        dagger.transform.position = grip;
        foreach (var part in model.GetComponentsInChildren<MeshRenderer>(true))
        {
            Transform t = part.transform;
            if (t.IsChildOf(weapon.piramideSuperior) ||
                (weapon.piramideBrancaSuperior && t.IsChildOf(weapon.piramideBrancaSuperior)) ||
                (weapon.baseLaminaSuperior && t.IsChildOf(weapon.baseLaminaSuperior))) continue;
            var filter = part.GetComponent<MeshFilter>();
            if (!filter || !filter.sharedMesh || part.forceRenderingOff) continue;
            var copy = new GameObject(t.name);
            copy.transform.SetPositionAndRotation(t.position, t.rotation);
            copy.transform.localScale = t.lossyScale;
            copy.transform.SetParent(dagger.transform, true);
            copy.AddComponent<MeshFilter>().sharedMesh = filter.sharedMesh;
            copy.AddComponent<MeshRenderer>().sharedMaterials = part.sharedMaterials;
            hidden.Add(part);
            part.forceRenderingOff = true;
        }
        dagger.transform.SetParent(hand, true);
        AimDagger();
    }

    private void AimDagger()
    {
        if (!dagger || !hand) return;
        dagger.transform.position = hand.position;
        dagger.transform.rotation = Quaternion.FromToRotation(player.rotation * bladeAxis, player.forward) * player.rotation;
    }

    public void Begin()
    {
        start = player.position;
        lunging = true;
        var shader = Resources.Load<Shader>("GlaivePhase");
        if (!shader) return;
        energy = new Material(shader);
        ghost = new Material(shader);
        ghost.SetFloat("_Opacity", 0.23f);
        if (dagger)
        {
            foreach (var piece in dagger.GetComponentsInChildren<MeshRenderer>())
                piece.sharedMaterial = energy;
        }
        foreach (var skin in player.GetComponentsInChildren<SkinnedMeshRenderer>())
        {
            if (!skin.enabled || !skin.sharedMesh || skin.forceRenderingOff) continue;
            var slots = skin.sharedMaterials;
            skins.Add(skin, slots);
            var replacements = new Material[slots.Length];
            for (int i = 0; i < slots.Length; i++) replacements[i] = energy;
            skin.sharedMaterials = replacements;
        }
    }

    private void AimBone(string parent, string child, Vector3 direction)
    {
        if (!rig.TryGetValue(parent, out var joint) || !rig.TryGetValue(child, out var end)) return;
        if (!originalPose.ContainsKey(joint)) originalPose.Add(joint, joint.localRotation);
        joint.rotation = Quaternion.FromToRotation(end.position - joint.position, direction) * joint.rotation;
    }

    public void Draw()
    {
        if (lunging)
        {
            var f = player.forward;
            var r = player.right;
            var u = Vector3.up;
            AimBone("Hips", "Spine", u * 0.68f + f);
            AimBone("RightArm", "RightForeArm", f + r * 0.18f);
            AimBone("RightForeArm", "RightHand", f + u * 0.25f);
            AimBone("LeftArm", "LeftForeArm", -f - r * 0.35f);
            AimBone("LeftForeArm", "LeftHand", -f + u * 0.35f);
            AimBone("RightUpLeg", "RightLeg", f * 0.5f - u);
            AimBone("RightLeg", "RightFoot", -f - u * 0.15f);
            AimBone("LeftUpLeg", "LeftLeg", -f - u * 0.75f);
            AimBone("LeftLeg", "LeftFoot", -f - u * 0.3f);
            if (ghost && echoes.Count == 0)
            {
                foreach (var entry in skins)
                {
                    var mesh = new Mesh();
                    entry.Key.BakeMesh(mesh);
                    echoes.Add((mesh, player.worldToLocalMatrix * entry.Key.localToWorldMatrix));
                }
            }
            float distance = Vector3.Distance(player.position, start);
            for (int i = 1; i <= 3; i++)
            {
                float lag = i * 0.68f;
                if (distance < lag) break;
                var offset = Matrix4x4.Translate((start - player.position).normalized * lag);
                foreach (var echo in echoes)
                    for (int sub = 0; sub < echo.mesh.subMeshCount; sub++)
                        Graphics.DrawMesh(echo.mesh, offset * player.localToWorldMatrix * echo.local, ghost,
                            player.gameObject.layer, null, sub, null, ShadowCastingMode.Off, false);
            }
        }
        AimDagger();
    }

    public void Release()
    {
        foreach (var pair in originalPose) if (pair.Key) pair.Key.localRotation = pair.Value;
        foreach (var pair in skins) if (pair.Key) pair.Key.sharedMaterials = pair.Value;
        foreach (var mesh in echoes) Object.Destroy(mesh.mesh);
        foreach (var part in hidden) if (part) part.forceRenderingOff = false;
        if (dagger) { dagger.SetActive(false); Object.Destroy(dagger); }
        if (energy) Object.Destroy(energy);
        if (ghost) Object.Destroy(ghost);
    }
}
