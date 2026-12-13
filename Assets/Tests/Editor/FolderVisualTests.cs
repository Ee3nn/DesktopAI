using System;
using NUnit.Framework;
using UnityEditor;
using UnityEngine;

public sealed class FolderVisualTests
{
    [Test]
    public void ModelStaysUprightCenteredAndFacesPlayerFromEverySide()
    {
        var root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Folder.prefab");
        try
        {
            var visual = root.transform.Find("Folder Visual");
            var facingType = Type.GetType("FolderVisualFacing, Assembly-CSharp", true);
            var facing = root.GetComponent(facingType);
            Assert.That(facing, Is.Not.Null);
            var rootRotation = root.transform.rotation;
            var directions = new[]
            {
                new Vector3(0f, 4f, 3f), new Vector3(3f, -2f, 0f),
                new Vector3(0f, 1f, -3f), new Vector3(-3f, 5f, 0f)
            };
            foreach (var direction in directions)
            {
                facingType.GetMethod("FaceDirection", System.Reflection.BindingFlags.Instance |
                    System.Reflection.BindingFlags.NonPublic).Invoke(facing, new object[] { direction });
                var horizontal = new Vector3(direction.x, 0f, direction.z).normalized;
                Assert.That(Vector3.Dot(visual.up, horizontal), Is.GreaterThan(0.999f));
                Assert.That(Vector3.Dot(visual.right, Vector3.down), Is.GreaterThan(0.999f),
                    "The landscape folder must be flipped 180 degrees with local X pointing down.");
                Assert.That(Mathf.Abs(Vector3.Dot(visual.forward, Vector3.up)), Is.LessThan(0.001f),
                    "The model's longer Z axis must be horizontal for a landscape folder.");
                var renderers = visual.GetComponentsInChildren<MeshRenderer>();
                var bounds = renderers[0].bounds;
                foreach (var renderer in renderers)
                    bounds.Encapsulate(renderer.bounds);
                Assert.That(Vector3.Distance(bounds.center, root.transform.position), Is.LessThan(0.001f));
                Assert.That(root.transform.rotation, Is.EqualTo(rootRotation));
            }
            var rotation = visual.rotation;
            facingType.GetMethod("FaceDirection", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(facing, new object[] { Vector3.up });
            Assert.That(visual.rotation, Is.EqualTo(rotation), "Directly overhead must not cause an unstable rotation.");
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }

    [Test]
    public void SharedFolderUsesModelWithoutChangingInteractionRoot()
    {
        var root = PrefabUtility.LoadPrefabContents("Assets/Prefabs/Folder.prefab");
        try
        {
            Assert.That(root.GetComponent(Type.GetType("FolderDropTarget, Assembly-CSharp", true)), Is.Not.Null);
            Assert.That(root.GetComponent<BoxCollider>().enabled, Is.True);
            Assert.That(root.GetComponent<BoxCollider>().size, Is.EqualTo(Vector3.one));
            Assert.That(root.GetComponent<MeshFilter>().sharedMesh, Is.Null);
            var visual = root.transform.Find("Folder Visual");
            Assert.That(visual, Is.Not.Null);
            var renderers = visual.GetComponentsInChildren<MeshRenderer>();
            Assert.That(renderers.Length, Is.EqualTo(2));
            foreach (var renderer in renderers)
            {
                Assert.That(renderer.enabled, Is.True);
                Assert.That(renderer.GetComponent<MeshFilter>().sharedMesh, Is.Not.Null);
                foreach (var material in renderer.sharedMaterials)
                {
                    Assert.That(material, Is.Not.Null);
                    Assert.That(material.shader.isSupported, Is.True);
                    Debug.Log($"Folder model material: {material.name}, shader: {material.shader.name}");
                }
            }
            foreach (var collider in visual.GetComponentsInChildren<Collider>())
                Assert.That(collider.enabled, Is.False, "Visual must not add competing collision surfaces.");

            var labelType = Type.GetType("BlockWorldLabel, Assembly-CSharp", true);
            var label = root.GetComponent(labelType);
            if (label == null)
                label = root.AddComponent(labelType);
            labelType.GetMethod("LateUpdate", System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.NonPublic).Invoke(label, null);
            var labelTransform = root.transform.Find("Projected Label");
            foreach (var renderer in renderers)
                Assert.That(labelTransform.position.y, Is.GreaterThan(renderer.bounds.max.y));
        }
        finally
        {
            PrefabUtility.UnloadPrefabContents(root);
        }
    }
}
