using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace MeleeOverhaul;

/// <summary>
/// The mesh and renderer calls that differ between the game (IL2CPP wrappers) and a normal Unity project.
/// In the Unity editor each of these is a single plain call (mesh.vertices, mesh.boneWeights = w, ...).
/// </summary>
internal static class MeshIO
{
    public static Vector3[] Vertices(Mesh m)
    {
        var a = m.vertices;
        var r = new Vector3[a.Length];
        for (int i = 0; i < r.Length; i++) r[i] = a[i];
        return r;
    }

    public static BoneWeight[] Weights(Mesh m)
    {
        var a = m.boneWeights;
        var r = new BoneWeight[a.Length];
        for (int i = 0; i < r.Length; i++) r[i] = a[i];
        return r;
    }

    public static Matrix4x4[] Bindposes(Mesh m)
    {
        var a = m.bindposes;
        var r = new Matrix4x4[a.Length];
        for (int i = 0; i < r.Length; i++) r[i] = a[i];
        return r;
    }

    public static List<int[]> Triangles(Mesh m)
    {
        var list = new List<int[]>();
        for (int s = 0; s < m.subMeshCount; s++)
        {
            var a = m.GetTriangles(s);
            var r = new int[a.Length];
            for (int i = 0; i < r.Length; i++) r[i] = a[i];
            list.Add(r);
        }
        return list;
    }

    public static Transform[] Bones(SkinnedMeshRenderer smr)
    {
        var a = smr.bones;
        if (a is null) return new Transform[0];
        var r = new Transform[a.Length];
        for (int i = 0; i < r.Length; i++) r[i] = a[i];
        return r;
    }

    public static void SetBones(SkinnedMeshRenderer smr, Transform[] bones)
    {
        var a = new Il2CppReferenceArray<Transform>(bones.Length);
        for (int i = 0; i < bones.Length; i++) a[i] = bones[i];
        smr.bones = a;
    }

    public static void SetWeights(Mesh m, BoneWeight[] w) => m.boneWeights = new Il2CppStructArray<BoneWeight>(w);

    public static void SetBindposes(Mesh m, Matrix4x4[] b) => m.bindposes = new Il2CppStructArray<Matrix4x4>(b);

    public static Mesh Copy(Mesh m) => Object.Instantiate(m.Cast<Object>())?.TryCast<Mesh>();
}
