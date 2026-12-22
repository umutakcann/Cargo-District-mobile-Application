using CargoDistrict.Sim;
using UnityEngine;
using UnityEngine.EventSystems;
#if CD_INPUTSYSTEM && ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace CargoDistrict.Game
{
    /// <summary>
    /// Sahne gerektirmez: herhangi bir sahnede Play'e basınca oyun kendini kurar (kamera, ışık, dünya, arayüz).
    /// Sahnede zaten bir GameController varsa hiçbir şey yapmaz. Kapatmak için sahneye "CargoDistrictNoAutoStart" adlı boş nesne koyun.
    /// </summary>
    public static class Bootstrap
    {
        /// <summary>Bilgisayarda oyun her zaman ekranın kendi çözünürlüğünde, tam ekran açılır; kenarlar yumuşatılır.</summary>
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        static void Picture()
        {
            QualitySettings.antiAliasing = Application.isMobilePlatform ? 2 : 4;
            if (Application.isMobilePlatform)
            {
                Screen.sleepTimeout = SleepTimeout.NeverSleep; // şehir izlenirken ekran kendiliğinden kapanmasın
                // telefon kalite ayarında gölge 20 birimde bitiyordu, kamera daha uzakta olduğu için hiç görünmüyordu
                QualitySettings.shadows = ShadowQuality.HardOnly; QualitySettings.shadowDistance = 60; QualitySettings.shadowResolution = ShadowResolution.High; QualitySettings.shadowCascades = 0;
            }
#if UNITY_STANDALONE && !UNITY_EDITOR
            if (!Application.isBatchMode) Screen.SetResolution(Display.main.systemWidth, Display.main.systemHeight, FullScreenMode.FullScreenWindow);
#endif
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void AutoStart()
        {
            if (GameController.I != null && GameController.I.Sim != null) return;
            if (GameObject.Find("CargoDistrictNoAutoStart") != null) return;
            Build();
        }

        public static GameController Build()
        {
            // Main sahnesinde bu nesnelerin hepsi hazırdır ve Inspector'dan düzenlenir; eksik olan burada üretilir.
            var gc = Find1<GameController>();
            var root = gc ? gc.gameObject : new GameObject("CargoDistrict");
            if (!gc) gc = root.AddComponent<GameController>();

            var rig = Find1<CameraRig>();
            foreach (var c in FindAll<Camera>()) if (!rig || c.gameObject != rig.gameObject) c.gameObject.SetActive(false);
            if (!rig)
            {
                var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
                camGo.transform.SetParent(root.transform, false); camGo.AddComponent<AudioListener>();
                rig = camGo.AddComponent<CameraRig>();
            }

            var day = Find1<DayNight>();
            foreach (var l in FindAll<Light>()) if (l.type == LightType.Directional && (!day || l.gameObject != day.gameObject)) l.gameObject.SetActive(false);
            if (!day) { var sunGo = new GameObject("Sun"); sunGo.transform.SetParent(root.transform, false); sunGo.AddComponent<DayNight>(); }

            var world = Find1<WorldView>();
            if (!world) { var go = new GameObject("City"); go.transform.SetParent(root.transform, false); world = go.AddComponent<WorldView>(); }
            var vv = Find1<VehicleView>();
            if (!vv) { var go = new GameObject("Vehicles"); go.transform.SetParent(root.transform, false); vv = go.AddComponent<VehicleView>(); }

            if (Find1<EventSystem>() == null)
            {
                var es = new GameObject("EventSystem"); es.transform.SetParent(root.transform, false);
                es.AddComponent<EventSystem>();
#if CD_INPUTSYSTEM && ENABLE_INPUT_SYSTEM
                es.AddComponent<InputSystemUIInputModule>();
#else
                es.AddComponent<StandaloneInputModule>();
#endif
            }

            var ui = root.GetComponent<UI.UiRoot>(); if (!ui) ui = root.AddComponent<UI.UiRoot>();
            var tools = root.GetComponent<ToolController>(); if (!tools) tools = root.AddComponent<ToolController>();
            gc.SimReplaced += sim =>
            {
                world.Bind(sim); vv.Bind(sim);
                rig.MapSize = sim.Map.Size;
                var depot = sim.OwnedDepots().Count > 0 ? sim.OwnedDepots()[0] : null;
                var focus = depot != null ? Grid.W(depot.X + 1, depot.Y + 1) : Grid.W(sim.Map.Size / 2.0, sim.Map.Size / 2.0);
                var plot = Founding.Meadow(sim) && depot == null ? sim.Map.Parcels.Find(p => p.Starter) : null;
                if (plot != null) focus = Grid.W(plot.X0 + 5, plot.Y0 + 5); // boş kıyı: oyuncunun arazisi ve deniz
                rig.Frame(focus, depot != null ? rig.StartDistance : plot != null ? rig.StartDistanceNoDepot : 40);
            };
            Audio.Sfx.Init(root);
            tools.Init(gc, rig, vv);
            ui.Init(gc, rig, tools);
            return gc;
        }
    
        // Unity 6'da FindObjectOfType eskidi (uyarı); 2023.1+ için yeni API.
#if UNITY_2023_1_OR_NEWER
        static T Find1<T>() where T : Object => Object.FindFirstObjectByType<T>();
        static T[] FindAll<T>() where T : Object => Object.FindObjectsByType<T>(FindObjectsSortMode.None);
#else
        static T Find1<T>() where T : Object => Object.FindObjectOfType<T>();
        static T[] FindAll<T>() where T : Object => Object.FindObjectsOfType<T>();
#endif
}
}
