using UnityEngine;

namespace CritterCrafter
{
    /// <summary>A creature you are working on. Open it with Window > Critter Crafter (or double-click it).</summary>
    [CreateAssetMenu(menuName = "Critter Crafter/Critter", fileName = "New Critter", order = 0)]
    public class CritterAsset : ScriptableObject
    {
        public CritterModel model = new CritterModel();
    }
}
