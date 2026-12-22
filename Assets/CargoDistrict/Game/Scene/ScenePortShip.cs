using CargoDistrict.Sim;
using UnityEngine;

namespace CargoDistrict.Game
{
    /// <summary>
    /// Liman gemisi: liman açılınca görünür, sefere batıya açılır ve döner. Rıhtımdaki yeri sahnedeki konumudur.
    /// Önü (+X) her zaman gittiği yöne bakar: rıhtımda kıyıya paralel, giderken batı, dönerken doğu.
    /// </summary>
    public class ScenePortShip : MonoBehaviour
    {
        public float SailDistance = 42;
        Vector3 dock; Renderer[] parts;

        void Start() { dock = transform.position; parts = GetComponentsInChildren<Renderer>(true); }

        void LateUpdate()
        {
            var sim = GameController.I ? GameController.I.Sim : null;
            var open = sim?.State.Port != null;
            float ease = 0, turn = 0; var back = false;
            if (open)
            {
                var (phase, tt) = Port.ShipPhase(sim); var t = (float)tt;
                var o = phase == "docked" ? 0 : t < 0.5f ? t * 2 : (1 - t) * 2;
                ease = o * o * (3 - 2 * o); turn = Mathf.Min(1, ease * 6); back = phase != "docked" && t >= 0.5f;
            }
            foreach (var r in parts) if (r) r.enabled = open && ease < 0.97f;
            transform.SetPositionAndRotation(dock + Vector3.left * (ease * SailDistance), Quaternion.Euler(0, -90 * (back ? 1 - turn : 1 + turn), 0));
        }
    }
}
