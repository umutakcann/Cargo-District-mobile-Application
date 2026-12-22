using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Haritanın hazır binası (çiftlik, market, işleme tesisi...). Taşırsan oyundaki yeri de değişir (en yakın kareye oturur; yol kapısı da birlikte taşınır).
    /// Alt parçaların rengini, boyunu değiştirebilir ya da parçaları silip kendi modelini koyabilirsin. Kimliği değiştirme.
    /// </summary>
    public class SceneBuilding : MonoBehaviour
    {
        public string Id, Kind;
        public Vector2Int Size = new Vector2Int(2, 2);
        [Tooltip("İşletme büyüyünce bu nesnenin yerine gelecek model var mı (Resources/Modeller, ..._s1). Kapatırsan hep sahnedeki hali görünür.")] public bool GrownModel;

        public Vector2Int TopLeft => new Vector2Int(Mathf.RoundToInt(transform.position.x - Size.x / 2f), Mathf.RoundToInt(-transform.position.z - Size.y / 2f));

        void OnDrawGizmosSelected()
        {
            Gizmos.color = new Color(0.28f, 0.88f, 0.81f);
            var t = TopLeft;
            Gizmos.DrawWireCube(Grid.W(t.x + Size.x / 2f, t.y + Size.y / 2f, 0.05f), new Vector3(Size.x, 0.1f, Size.y));
        }
    }
}
