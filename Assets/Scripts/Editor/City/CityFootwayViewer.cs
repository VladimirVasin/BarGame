using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace BarPromenade.Editor
{
    internal sealed class CityFootwayViewer : EditorWindow
    {
        private CityAmbientWalkPlan plan;
        private CityFootwaySurvey survey;
        private List<CityFootwaySurvey.Finding> issues;
        private Vector2 scroll;
        private bool live;
        private int profile;
        private static readonly string[] Profiles = { "Взрослый", "Ребёнок", "Тележка" };

        [MenuItem("Bar Promenade/City/Pedestrian network")]
        private static void Open() => GetWindow<CityFootwayViewer>("Тротуары City");

        private void OnEnable() => SceneView.duringSceneGui += Draw;
        private void OnDisable()
        {
            SceneView.duringSceneGui -= Draw;
            SceneView.RepaintAll();
        }

        private void OnGUI()
        {
            int chosen = GUILayout.Toolbar(profile, Profiles);
            if (chosen != profile) { profile = chosen; survey = null; SceneView.RepaintAll(); }
            if (GUILayout.Button("Проверить сеть")) Refresh();
            if (survey == null) return;
            EditorGUILayout.LabelField(live ? "City · коллайдеры загруженных районов" : "План City · без коллайдеров");
            EditorGUILayout.LabelField($"Сеть {survey.Total:F1} м · частей {survey.Metres.Count}");
            EditorGUILayout.LabelField($"Тротуары {survey.ByKind[0]:F1} м · повороты {survey.ByKind[1]:F1} м");
            EditorGUILayout.LabelField($"За пределами основной части {survey.OutsideLargest:F1} м");
            EditorGUILayout.HelpBox("Зелёный — основная сеть, синий — переход, оранжевый — отдельный участок. Жёлтые точки — концы путей, красные — места для проверки.", MessageType.Info);
            scroll = EditorGUILayout.BeginScrollView(scroll);
            foreach (var issue in issues)
                FocusPoint(issue.Position, issue.Reason + " · " + plan.LinkId(issue.Link));
            foreach (int end in survey.Ends)
                FocusPoint(plan.Graph.Nodes[end].Position, plan.Graph.Nodes[end].Id);
            for (int i = 0; i < survey.Component.Length; i++)
                if (survey.Component[i] >= 0 && survey.Component[i] != survey.Largest)
                    FocusPoint(plan.Sample(i, 0, out _), "№" + survey.Component[i] + " · " + plan.LinkId(i));
            EditorGUILayout.EndScrollView();
        }

        private static void FocusPoint(Vector3 p, string id)
        {
            if (GUILayout.Button($"{p:F1}  {id}", EditorStyles.miniButton) && SceneView.lastActiveSceneView != null)
                SceneView.lastActiveSceneView.Frame(new Bounds(p, Vector3.one * 7f), false);
        }

        private void Refresh()
        {
            var city = Application.isPlaying ? Object.FindAnyObjectByType<CityGameRoot>() : null;
            live = city && city.IsInitialized;
            var layout = live ? city.Layout : CityLayoutCache.GetOrGenerate(CityBlueprintCatalog.Default,
                CityGenerationSettings.Default, GameSessionState.DefaultCitySeed);
            var graph = live ? city.PedestrianPlan : CityLayoutCache.GetOrCreatePedestrianPlan(layout, layout.Seed);
            plan = live ? city.AmbientPedestrians.WalkPlan : new CityAmbientWalkPlan(graph, layout, CityDistrictBusPlanner.Create(layout));
            survey = new CityFootwaySurvey(graph, i => plan.Allows(i, profile == 1,
                profile == 2 ? CityWalkerLoad.Cart : CityWalkerLoad.None));
            issues = survey.Check(plan, CityPedestrianPlanner.CreateWalkableArea(graph), CityStreetSupportPlan.ForLayout(layout), live);
            Debug.Log("City " + Profiles[profile] + " " + survey + ", probes " + issues.Count);
            SceneView.RepaintAll();
        }

        private void Draw(SceneView view)
        {
            if (survey == null || Event.current.type != EventType.Repaint) return;
            Color old = Handles.color;
            Vector3 lift = Vector3.up * .12f;
            for (int i = 0; i < survey.Component.Length; i++)
            {
                if (survey.Component[i] < 0) continue;
                Handles.color = survey.Component[i] != survey.Largest ? new Color(1f,.48f,.1f) :
                    plan.Crossing(i) ? Color.cyan : Color.green;
                int pieces = Mathf.Max(1, Mathf.CeilToInt(plan.Length(i) / 1.5f));
                Vector3 a = plan.Sample(i, 0, out _) + lift;
                for (int j = 1; j <= pieces; j++)
                {
                    Vector3 b = plan.Sample(i, plan.Length(i) * j / pieces, out _) + lift;
                    Handles.DrawLine(a, b, 2f);
                    a = b;
                }
            }
            Handles.color = Color.yellow;
            foreach (int end in survey.Ends)
                Handles.DrawSolidDisc(plan.Graph.Nodes[end].Position + lift, Vector3.up, .45f);
            Handles.color = Color.red;
            foreach (var issue in issues) Handles.DrawSolidDisc(issue.Position + lift, Vector3.up, .4f);
            Handles.color = old;
        }
    }
}
