using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace BarPromenade
{
    /// <summary>
    /// Common game actions and their current bindings. Device reads stay here;
    /// callers name an action and the context that currently owns it.
    /// </summary>
    public static class GameInput
    {
        internal static bool MovementFocused { get; private set; } = true;
        internal static bool MovementAwaitingNeutral { get; private set; }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetMovementFocus()
        {
            MovementFocused = true;
            MovementAwaitingNeutral = false;
            Application.focusChanged -= HandleApplicationFocus;
            Application.focusChanged += HandleApplicationFocus;
        }

        internal static void HandleApplicationFocus(bool focused)
        {
            MovementFocused = focused;
            GameCursor.SetApplicationFocused(focused);
            if (!focused) MovementAwaitingNeutral = true;
        }

        internal static bool HomeRestPressed => CanRead(GameInputContext.Contextual) && Pressed(Keyboard.current?.fKey);
        internal static bool HomeLightPressed => CanRead(GameInputContext.Contextual) && Pressed(Keyboard.current?.lKey);
        internal static bool AlternateInteractPressed => CanRead(GameInputContext.Contextual) &&
            Keyboard.current != null && Keyboard.current.qKey.wasPressedThisFrame;
        internal static bool RehearseDrawPressed => CanRead(GameInputContext.Contextual) &&
            Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame;
        internal static bool RehearseLowerPressed => CanRead(GameInputContext.Contextual) &&
            Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame;

        public static bool CanRead(GameInputContext context)
        {
            if (!AlcoholBlackout.AllowInput(context)) return false;
            bool modalLocked = BarMinigameModalLock.IsAnyLocked;
            if (context == GameInputContext.PauseMenu && AlcoholBlackout.InProgress) modalLocked = false;
            return GameInputPolicy.Allows(
                context,
                SceneTransitionService.IsTransitioning,
                PauseMenuController.IsAnyPaused,
                GameTimeScaleRuntime.IsPaused,
                modalLocked,
                BarMinigameModalLock.BlocksMotorInput,
                DebugFreeCamera.BlocksWorldInput);
        }

        public static bool WasPressed(
            GameInputAction action,
            GameInputContext context = GameInputContext.Menu)
        {
            return CanRead(context) && ReadAction(action, false);
        }

        public static bool IsHeld(
            GameInputAction action,
            GameInputContext context = GameInputContext.Contextual)
        {
            return CanRead(context) && ReadAction(action, true);
        }

        public static void ReadDockCrane(float seconds, out Vector2 axes, out float wheel, out bool grip)
        {
            axes = Vector2.zero;
            wheel = 0f;
            grip = false;
            if (!GameCursor.ApplicationFocused || !CanRead(GameInputContext.Contextual)) return;
            var keys = Keyboard.current;
            if (keys != null) axes = new Vector2(
                (keys.dKey.isPressed ? 1 : 0) - (keys.aKey.isPressed ? 1 : 0),
                (keys.wKey.isPressed ? 1 : 0) - (keys.sKey.isPressed ? 1 : 0));
            var mouse = Mouse.current;
            Gamepad pad = Gamepad.current;
            Vector2 stick = pad?.leftStick.ReadValue() ?? Vector2.zero;
            if (stick.sqrMagnitude > axes.sqrMagnitude) axes = stick;
            float scroll = mouse?.scroll.ReadValue().y ?? 0f;
            wheel = Mathf.Abs(scroll) >= 120f ? Mathf.Clamp(scroll / 120f, -8f, 8f) : Mathf.Clamp(scroll, -1f, 1f);
            wheel += (pad?.rightStick.ReadValue().y ?? 0f) * 5f * seconds;
            grip = Pressed(mouse?.leftButton) || Pressed(pad?.rightTrigger);
        }

        internal static bool StickOwnsMovement { get; private set; }

        public static Vector2 ReadMovement()
        {
            StickOwnsMovement = false;
            // A key-up can arrive while the window no longer receives input.
            // Require a neutral device state before accepting another walk;
            // CanRead stays independent so physical impulses still move him.
            if (!MovementFocused) return Vector2.zero;
            if (MovementAwaitingNeutral)
            {
                Keyboard keys = Keyboard.current;
                bool keyHeld = keys != null && (keys.wKey.isPressed || keys.sKey.isPressed ||
                    keys.aKey.isPressed || keys.dKey.isPressed);
                bool stickHeld = Gamepad.current != null &&
                    Gamepad.current.leftStick.ReadValue().sqrMagnitude > .0001f;
                if (!keyHeld && !stickHeld) MovementAwaitingNeutral = false;
                return Vector2.zero;
            }
            if (!CanRead(GameInputContext.Movement))
            {
                return Vector2.zero;
            }

            Keyboard keyboard = Keyboard.current;
            Vector2 movement = keyboard == null ? Vector2.zero : new Vector2(
                (keyboard.dKey.isPressed ? 1f : 0f) -
                (keyboard.aKey.isPressed ? 1f : 0f),
                (keyboard.wKey.isPressed ? 1f : 0f) -
                (keyboard.sKey.isPressed ? 1f : 0f));
            Gamepad gamepad = Gamepad.current;
            if (gamepad != null)
            {
                Vector2 stick = gamepad.leftStick.ReadValue();
                if (stick.sqrMagnitude > movement.sqrMagnitude)
                {
                    StickOwnsMovement = true;
                    movement = stick;
                }
            }

            // Tank yaw and forward are independent, including W+A.
            return new Vector2(
                Mathf.Clamp(movement.x, -1f, 1f),
                Mathf.Clamp(movement.y, -1f, 1f));
        }

        public static int ReadMenuSelectionDelta(GameInputContext context)
        {
            if (!CanRead(context))
            {
                return 0;
            }

            if (KeyboardUp() || KeyboardLeft()) return -1;
            if (KeyboardDown() || KeyboardRight()) return 1;
            Gamepad gamepad = Gamepad.current;
            if (gamepad == null) return 0;
            if (Pressed(gamepad.dpad.up) || Pressed(gamepad.dpad.left) ||
                Pressed(gamepad.leftStick.up) || Pressed(gamepad.leftStick.left))
                return -1;
            return Pressed(gamepad.dpad.down) || Pressed(gamepad.dpad.right) ||
                   Pressed(gamepad.leftStick.down) || Pressed(gamepad.leftStick.right)
                ? 1 : 0;
        }

        public static int ReadMenuVerticalSelectionDelta(GameInputContext context)
        {
            if (!CanRead(context)) return 0;
            if (KeyboardUp()) return -1;
            if (KeyboardDown()) return 1;
            Gamepad gamepad = Gamepad.current;
            if (Pressed(gamepad?.dpad.up) || Pressed(gamepad?.leftStick.up)) return -1;
            return Pressed(gamepad?.dpad.down) || Pressed(gamepad?.leftStick.down) ? 1 : 0;
        }

        public static int ReadMenuHorizontalSelectionDelta(GameInputContext context)
        {
            if (!CanRead(context)) return 0;
            if (KeyboardLeft()) return -1;
            if (KeyboardRight()) return 1;
            Gamepad gamepad = Gamepad.current;
            if (Pressed(gamepad?.dpad.left) || Pressed(gamepad?.leftStick.left)) return -1;
            return Pressed(gamepad?.dpad.right) || Pressed(gamepad?.leftStick.right) ? 1 : 0;
        }

        public static int ReadGridSelectionDelta(int columns)
        {
            if (!CanRead(GameInputContext.Menu)) return 0;
            if (KeyboardLeft()) return -1;
            if (KeyboardRight()) return 1;
            if (KeyboardUp()) return -columns;
            if (KeyboardDown()) return columns;
            Gamepad gamepad = Gamepad.current;
            if (gamepad == null) return 0;
            if (Pressed(gamepad.dpad.left)) return -1;
            if (Pressed(gamepad.dpad.right)) return 1;
            if (Pressed(gamepad.dpad.up)) return -columns;
            return Pressed(gamepad.dpad.down) ? columns : 0;
        }

        public static int ReadCounterSelectionDelta()
        {
            if (!CanRead(GameInputContext.Gameplay)) return 0;
            Keyboard keyboard = Keyboard.current;
            if (Pressed(keyboard?.wKey)) return -1;
            if (Pressed(keyboard?.sKey)) return 1;
            Gamepad gamepad = Gamepad.current;
            if (Pressed(gamepad?.dpad.up)) return -1;
            return Pressed(gamepad?.dpad.down) ? 1 : 0;
        }

        /// <summary>Continuous planar input for a modal world activity, independent of locomotion.</summary>
        public static Vector2 ReadModalMovement()
        {
            if (!CanRead(GameInputContext.Menu)) return Vector2.zero;
            Keyboard keys = Keyboard.current;
            Vector2 result = keys == null ? Vector2.zero : new Vector2(
                (keys.dKey.isPressed || keys.rightArrowKey.isPressed ? 1f : 0f) -
                (keys.aKey.isPressed || keys.leftArrowKey.isPressed ? 1f : 0f),
                (keys.wKey.isPressed || keys.upArrowKey.isPressed ? 1f : 0f) -
                (keys.sKey.isPressed || keys.downArrowKey.isPressed ? 1f : 0f));
            Vector2 stick = Gamepad.current != null ? Gamepad.current.leftStick.ReadValue() : Vector2.zero;
            return Vector2.ClampMagnitude(stick.sqrMagnitude > result.sqrMagnitude ? stick : result, 1f);
        }

        public static float ReadModalRotationDelta(float seconds)
        {
            if (!CanRead(GameInputContext.Menu)) return 0f;
            Keyboard keys = Keyboard.current;
            Gamepad pad = Gamepad.current;
            float turn = (keys != null && keys.rKey.isPressed || pad != null && pad.rightShoulder.isPressed ? 1f : 0f) -
                (keys != null && keys.qKey.isPressed || pad != null && pad.leftShoulder.isPressed ? 1f : 0f);
            float wheel = Mouse.current != null ? Mouse.current.scroll.ReadValue().y : 0f;
            return turn * 100f * Mathf.Max(0f, seconds) + Mathf.Clamp(wheel / 120f, -4f, 4f) * 15f;
        }

        internal static bool PistolChoiceRequested =>
            Read(Mouse.current?.rightButton, true) && Pressed(Mouse.current?.leftButton);

        internal static bool SwapHandsPressed => Pressed(Keyboard.current?.xKey);

        internal static bool ChoiceLeftHeld => Read(Mouse.current?.leftButton, true);
        internal static bool ChoiceRightHeld => Read(Mouse.current?.rightButton, true);

        public static Vector2 ModalPointerPosition => CanRead(GameInputContext.Menu) && Mouse.current != null
            ? Mouse.current.position.ReadValue() : Vector2.zero;
        public static bool ModalPointerPressed => CanRead(GameInputContext.Menu) && Pressed(Mouse.current?.leftButton);
        public static bool ModalPointerHeld => CanRead(GameInputContext.Menu) && Read(Mouse.current?.leftButton, true);

        /// <summary>Live mouse instruments use contextual pause/focus gates, independently of camera sensitivity.</summary>
        public static Vector2 ReadContextualMouseDelta() => GameCursor.ApplicationFocused &&
            CanRead(GameInputContext.Contextual) && Mouse.current != null
                ? Mouse.current.delta.ReadValue() : Vector2.zero;
        public static Vector2 ReadContextualStick() => GameCursor.ApplicationFocused &&
            CanRead(GameInputContext.Contextual) && Gamepad.current != null
                ? Gamepad.current.rightStick.ReadValue() : Vector2.zero;

        public static Vector2 ReadNightmareLook(float seconds) => ReadContextualMouseDelta() * .1f +
            Vector2.Scale(ReadContextualStick(), new Vector2(150f, 120f)) * seconds;

        public static bool SingingHeld => GameCursor.ApplicationFocused &&
            CanRead(GameInputContext.Contextual) && (Read(Mouse.current?.leftButton, true) || Read(Gamepad.current?.rightTrigger, true));

        private static bool ReadAction(GameInputAction action, bool held)
        {
            Keyboard keyboard = Keyboard.current;
            Gamepad gamepad = Gamepad.current;
            switch (action)
            {
                case GameInputAction.Interact:
                    return Read(keyboard?.eKey, held) ||
                           Read(keyboard?.enterKey, held) ||
                           Read(gamepad?.buttonSouth, held);
                case GameInputAction.PuzzlePreviousControl:
                    return Read(keyboard?.leftArrowKey, held) || Read(keyboard?.aKey, held) || Read(gamepad?.dpad.left, held);
                case GameInputAction.PuzzleNextControl:
                    return Read(keyboard?.rightArrowKey, held) || Read(keyboard?.dKey, held) || Read(gamepad?.dpad.right, held);
                case GameInputAction.PuzzleExit:
                    return Read(keyboard?.qKey, held) || Read(gamepad?.buttonEast, held);
                case GameInputAction.LeavePhoneBooth:
                    return Read(keyboard?.escapeKey, held) || Read(keyboard?.qKey, held) || Read(gamepad?.buttonEast, held);
                case GameInputAction.Confirm:
                    return ReadAction(GameInputAction.Submit, held) ||
                           Read(keyboard?.spaceKey, held);
                case GameInputAction.Submit:
                    return ReadAction(GameInputAction.Interact, held) ||
                           Read(keyboard?.numpadEnterKey, held);
                case GameInputAction.Cancel:
                    return Read(keyboard?.escapeKey, held) ||
                           Read(gamepad?.buttonEast, held);
                case GameInputAction.GamepadCancel:
                    return Read(gamepad?.buttonEast, held);
                case GameInputAction.Pause:
                    return Read(keyboard?.escapeKey, held) ||
                           Read(gamepad?.startButton, held);
                case GameInputAction.Inventory:
                    return Read(keyboard?.iKey, held) ||
                           Read(gamepad?.buttonNorth, held);
                case GameInputAction.Journal:
                    return Read(keyboard?.jKey, held) ||
                           Read(gamepad?.rightShoulder, held);
                case GameInputAction.UseItem:
                    return Read(keyboard?.uKey, held) ||
                           Read(gamepad?.buttonWest, held);
                case GameInputAction.CounterConfirm:
                    return Read(keyboard?.spaceKey, held) ||
                           Read(gamepad?.buttonWest, held);
                case GameInputAction.TuneRadio:
                    return Read(keyboard?.qKey, held) || Read(gamepad?.dpad.left, held);
                case GameInputAction.SkipRide:
                    return Read(keyboard?.f10Key, held) || Read(gamepad?.dpad.up, held);
                case GameInputAction.Sprint:
                    return Read(keyboard?.leftShiftKey, held) ||
                           Read(keyboard?.rightShiftKey, held) ||
                           Read(gamepad?.leftStickButton, held);
                case GameInputAction.MeleeAttack:
                    return Read(Mouse.current?.leftButton, held) || Read(gamepad?.rightTrigger, held);
                case GameInputAction.VodkaSip:
                    return (GameCursor.GameplayMouseInputAllowed && Read(Mouse.current?.leftButton, held)) || Read(gamepad?.rightTrigger, held);
                case GameInputAction.CheckWatch:
                    return Read(keyboard?.hKey, held) || Read(gamepad?.dpad.down, held);
                case GameInputAction.MeleeBlock:
                    return Read(Mouse.current?.rightButton, held) || Read(gamepad?.leftTrigger, held);
                case GameInputAction.CombatReset:
                    return false; // Round reset is an explicit toolbar action; R/X belongs to reload.
                case GameInputAction.CombatReload:
                    return Read(keyboard?.rKey, held) || Read(gamepad?.buttonWest, held);
                case GameInputAction.CutscenePause:
                    return Read(keyboard?.spaceKey, held) || Read(gamepad?.buttonSouth, held);
                case GameInputAction.CutsceneRestart:
                    return Read(keyboard?.rKey, held) || Read(gamepad?.buttonWest, held);
                case GameInputAction.CombatMode:
                    return Read(keyboard?.tabKey, held) || Read(gamepad?.buttonNorth, held);
                case GameInputAction.CombatStep:
                    return Read(keyboard?.spaceKey, held) || Read(gamepad?.buttonSouth, held);
                case GameInputAction.CombatKick:
                    return Read(keyboard?.qKey, held) || Read(gamepad?.buttonEast, held);
                case GameInputAction.CombatFocus:
                    return (GameCursor.GameplayMouseInputAllowed && Read(Mouse.current?.middleButton, held)) || Read(gamepad?.rightStickButton, held);
                case GameInputAction.EquipPistol:
                    return Read(keyboard?.digit1Key, held);
                case GameInputAction.EquipCrowbar:
                    return Read(keyboard?.digit2Key, held);
                case GameInputAction.EquipShotgun:
                    return Read(keyboard?.digit3Key, held);
                case GameInputAction.CombatNextWeapon:
                    return Read(gamepad?.dpad.right, held);
                default:
                    return false;
            }
        }

        private static bool KeyboardLeft() =>
            Pressed(Keyboard.current?.leftArrowKey) || Pressed(Keyboard.current?.aKey);
        private static bool KeyboardRight() =>
            Pressed(Keyboard.current?.rightArrowKey) || Pressed(Keyboard.current?.dKey);
        private static bool KeyboardUp() =>
            Pressed(Keyboard.current?.upArrowKey) || Pressed(Keyboard.current?.wKey);
        private static bool KeyboardDown() =>
            Pressed(Keyboard.current?.downArrowKey) || Pressed(Keyboard.current?.sKey);
        private static bool Pressed(ButtonControl button) => Read(button, false);
        private static bool Read(ButtonControl button, bool held) =>
            button != null && (held ? button.isPressed : button.wasPressedThisFrame);
    }
}
