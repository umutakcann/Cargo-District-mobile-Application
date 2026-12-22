using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>Basit biçim hedefi: oyunda tek ağda birleştirilir (MeshBatch), sahne kurulurken ayrı düzenlenebilir nesne olur (editör).</summary>
    public interface IShapes
    {
        void Box(Vector3 center, Vector3 size, float yaw, Color c, bool bottom = false);
        void Cyl(Vector3 basePos, float r0, float r1, float height, Color c, int seg = 8);
        void Ball(Vector3 center, float r, Color c);
    }
}
