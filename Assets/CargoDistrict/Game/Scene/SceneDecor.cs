using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>Sahnedeki tek süs (ağaç vb.). Serbestçe taşı, büyüt, çoğalt, sil ya da modelini değiştir. Oyuncu üstüne bir şey kurarsa oyunda gizlenir.</summary>
    public class SceneDecor : MonoBehaviour
    {
        [Tooltip("Oyuncu bu kareye yol/bina yapınca nesne gizlensin.")] public bool HideWhenBuiltOver = true;
    }
}
