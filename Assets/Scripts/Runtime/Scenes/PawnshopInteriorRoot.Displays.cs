using System;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;

namespace BarPromenade
{
    public sealed partial class PawnshopInteriorRoot
    {
        // Keep the dial, blades and price card legible across the depth of each display.
        private IDisposable inspectionFocus;
        private const float DisplayRadius = 1.17f;
        private NarrativeInteraction amphora;
        private TextMeshPro priceCard;

        private void BeginInspection(PlayerInteractor _) =>
            inspectionFocus ??= Rendering.CinematicDepthOfField.SuspendPresentation();

        private void EndInspection(PlayerInteractor _)
        {
            inspectionFocus?.Dispose();
            inspectionFocus = null;
        }

        private void BuildDisplays()
        {
            Inspect("Crutches", Vector3.right, 2.39f, .04f);
            Inspect("DeskFan", Vector3.back, 1.54f, .13f, .08f);
            Inspect("AlarmClock", Vector3.right, 1.54f, .15f, .09f);
            Inspect("RollerSkate", Vector3.left, 1.54f, .26f, .065f);
            amphora = Inspect("Amphora", Vector3.left, 1.75f, .32f, .12f);
            priceCard = BuildPriceCard();
            RefreshAmphoraOffer();

            NarrativeInteraction Inspect(string name, Vector3 front, float distance, float elevation, float surfaceDepth = 0f)
            {
                Transform subject = World.GetAnchor(name);
                var bounds = AlpineVillageNarrativeBuilder.RendererBounds(subject);
                // Focus on the dial, grille or card facing the customer.
                bounds.center += front * surfaceDepth;
                Vector3 floor = subject.position - Vector3.up * subject.position.y;
                Vector3 dock = floor + front * distance;
                if (!Layout.Contains(dock, .34f))
                    throw new InvalidOperationException("Blocked pawnshop inspection: " + name);
                var definition = DisplayDefinition(name, "pawnshop.inspect." + name);
                var staging = NarrativeStagingPlan.Standing(dock, Quaternion.LookRotation(-front), bounds,
                    Vector3.Cross(Vector3.up, front), NarrativeCameraMode.ObjectCloseUp,
                    front + Vector3.up * elevation, authoredFocusBoundsOnly: true);
                var host = new GameObject(definition.Id);
                host.transform.SetParent(World.Root, false);
                var inspection = host.AddComponent<NarrativeInteraction>();
                inspection.PreparingPlayer += BeginInspection;
                inspection.RestoringPlayer += EndInspection;
                inspection.Configure(definition, subject, staging,
                    floor + front * .63f + Vector3.up * .88f, DisplayRadius);
                return inspection;
            }

            TextMeshPro BuildPriceCard()
            {
                const string anchor = "PriceCard";
                var label = new GameObject(anchor, typeof(TextMeshPro)).GetComponent<TextMeshPro>();
                label.transform.SetParent(World.Root, false);
                label.transform.SetPositionAndRotation(World.GetAnchor(anchor).position,
                    Quaternion.LookRotation(World.Root.right));
                label.rectTransform.sizeDelta = new Vector2(.36f, .292f);
                label.font = CemeteryPlaqueFont.Get();
                label.fontStyle = FontStyles.Bold;
                label.alignment = TextAlignmentOptions.Center;
                label.fontSize = .34f;
                label.color = new Color(.12f, .09f, .07f);
                label.renderer.shadowCastingMode = ShadowCastingMode.Off;
                return label;
            }
        }

        private static NarrativeInteractionDefinition DisplayDefinition(string name, string prompt) =>
            new NarrativeInteractionDefinition("pawnshop-" + name, prompt,
                new[] { new NarrativePage("pawnshop.thought." + name) }, requiresRunningGameTime: false);

        // Returning from the street can wake the same shop without running Awake again.
        private void RefreshAmphoraOffer()
        {
            bool discounted = GameSessionState.GetQuestStatus(QuestId.FindAmmunition) == QuestStatus.Completed;
            string key = discounted ? "pawnshop.inspect.discount" : "pawnshop.inspect.Amphora";
            if (amphora.PromptKey != key)
                amphora.Configure(DisplayDefinition("Amphora", key), amphora.SubjectRoot,
                    amphora.Staging, amphora.InteractionPosition, DisplayRadius);
            string title = LocalizationService.Get(discounted ? "pawnshop.amphora.used" : "pawnshop.amphora.name");
            string offer = discounted
                ? $"<color=#942118>{LocalizationService.Get("pawnshop.amphora.sale")}</color>  <s>9999$</s>\n<size=235%><color=#942118>10$</color></size>"
                : "<size=245%>9999$</size>";
            priceCard.text = title + "\n" + offer;
        }
    }
}
