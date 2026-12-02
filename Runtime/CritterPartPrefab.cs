using System.Collections.Generic;
using UnityEngine;

namespace CritterCrafter
{
    /// <summary>
    /// A reusable group of shapes and eyes (your own "advanced shapes"), stored relative to its pivot.
    /// Create one from a selection in the Build tab; it then appears in the shape library.
    /// </summary>
    [CreateAssetMenu(menuName = "Critter Crafter/Part Prefab", fileName = "New Critter Part", order = 1)]
    public class CritterPartPrefab : ScriptableObject
    {
        public List<ShapeNode> shapes = new List<ShapeNode>();
        public List<EyeNode> eyes = new List<EyeNode>();
        public List<MeshVolume> volumes = new List<MeshVolume>();
        [TextArea] public string description;
    }
}
