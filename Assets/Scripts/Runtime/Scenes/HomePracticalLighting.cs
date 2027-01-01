using UnityEngine;

namespace BarPromenade
{
    // The four local circuits belong to this loaded flat. Keep the entrance
    // light independent so a dark room never hides the way out.
    internal sealed class HomePracticalLighting : MonoBehaviour
    {
        private HomeInteriorRoot home;
        private Renderer bulb, diffuser;
        private CityLightHalo halo;
        private readonly Color main = new(3.2f, 1.45f, .38f);
        private readonly Color kitchen = new(1.62f, 1.5f, 1.29f);

        internal void Initialize(HomeInteriorRoot owner)
        {
            home = owner;
            bulb = home.Room.Find("Home Main Dirty Bulb").GetComponent<Renderer>();
            halo = bulb.GetComponentInChildren<CityLightHalo>(true);
            var panel = home.Room.Find("Home Kitchen Task Diffuser");
            if (panel) diffuser = panel.GetComponent<Renderer>();
        }

        private void Update()
        {
            if (!home || !home.IsInitialized || !GameInput.HomeLightPressed ||
                !GameCursor.ApplicationFocused || GameInputDevice.UsingGamepad ||
                GameTimeScaleRuntime.IsPaused || DebugFreeCamera.BlocksWorldInput || SceneTransitionService.IsTransitioning ||
                !home.Player.Interactor.InputEnabled || home.InteractionPrompt.HasHeldPage ||
                home.FixedCamera.ActiveShotKind == HomeCameraShotKind.Balcony ||
                home.FixedCamera.InBathroomPassage || home.AnimatedInteraction.IsActive &&
                !home.Bed.Resting && !home.DiningSeat.IsSeated && !home.Bed.EdgeSeat.IsSeated) return;
            var room = home.Atmosphere;
            var position = home.Player.GameObject.transform.position;
            Light nearest = room.MainLight;
            if (home.FixedCamera.ActiveShotKind == HomeCameraShotKind.Bathroom)
            {
                var bathroom = room.BathroomFlicker;
                nearest = bathroom.BathroomLight;
                bathroom.SwitchedOff = !bathroom.SwitchedOff;
            }
            else if (home.Bed.Resting || home.Bed.EdgeSeat.IsSeated ||
                !home.DiningSeat.IsSeated && Nearer(room.BedsideLight, nearest))
            {
                nearest = room.BedsideLight;
                room.BedsideOff = !room.BedsideOff;
                room.RefreshBedsideLamp(home.DayNight.WindowDayFactor);
            }
            else
            {
                if (!home.DiningSeat.IsSeated && Nearer(room.KitchenLight, nearest))
                    nearest = room.KitchenLight;
                nearest.enabled = !nearest.enabled;
                bool overhead = nearest == room.MainLight;
                if (overhead && halo) halo.SetVisible(nearest.enabled);
                Renderer surface = overhead ? bulb : diffuser;
                if (surface) RuntimePrimitiveFactory.SetColor(surface, nearest.enabled ?
                    (overhead ? main : kitchen) : new Color(.115f, .11f, .10f));
            }
            RetroAudio.PlayAt(RetroSfxId.JukeboxSwitch, nearest.transform.position, .29f);

            bool Nearer(Light a, Light b)
            {
                var first = a.transform.position - position;
                var second = b.transform.position - position;
                first.y = second.y = 0;
                return first.sqrMagnitude < second.sqrMagnitude;
            }
        }
    }
}
