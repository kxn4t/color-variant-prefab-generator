using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace Kanameliser.ColorVariantGenerator.Tests
{
    /// <summary>
    /// Creates in-memory GameObjects, meshes and materials for tests and destroys them afterwards.
    /// </summary>
    public abstract class TestObjectBase
    {
        private readonly List<Object> _createdObjects = new List<Object>();

        [TearDown]
        public void DestroyCreatedObjects()
        {
            for (int i = _createdObjects.Count - 1; i >= 0; i--)
            {
                if (_createdObjects[i] != null)
                    Object.DestroyImmediate(_createdObjects[i]);
            }
            _createdObjects.Clear();
        }

        protected GameObject CreateGameObject(string name, GameObject parent = null)
        {
            var gameObject = new GameObject(name);
            if (parent != null)
                gameObject.transform.SetParent(parent.transform, false);
            _createdObjects.Add(gameObject);
            return gameObject;
        }

        protected Material CreateMaterial(string name)
        {
            var material = new Material(Shader.Find("Hidden/InternalErrorShader")) { name = name };
            _createdObjects.Add(material);
            return material;
        }

        protected Mesh CreateMesh(string name)
        {
            var mesh = new Mesh { name = name };
            _createdObjects.Add(mesh);
            return mesh;
        }

        protected SkinnedMeshRenderer CreateSkinnedRenderer(GameObject parent, string name, Mesh mesh, params Material[] materials)
        {
            var renderer = CreateGameObject(name, parent).AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.sharedMaterials = materials;
            return renderer;
        }
    }
}
