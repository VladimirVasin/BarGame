using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.InputSystem.DualShock;
using UnityEngine.InputSystem.LowLevel;

namespace BarPromenade
{
    internal static class GameInputDevice
    {
        private static Gamepad activePad;
        internal static bool UsingGamepad => activePad != null;
        internal static bool UsingPlayStation => activePad is DualShockGamepad;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        internal static void Initialize()
        {
            activePad = Gamepad.current;
            InputSystem.onEvent -= ObserveInput;
            InputSystem.onEvent += ObserveInput;
            InputSystem.onDeviceChange -= DeviceChanged;
            InputSystem.onDeviceChange += DeviceChanged;
        }

        private static void DeviceChanged(InputDevice device, InputDeviceChange change)
        {
            if (device == activePad && (change == InputDeviceChange.Removed ||
                change == InputDeviceChange.Disconnected || change == InputDeviceChange.Disabled))
                activePad = null;
            if (device is Gamepad pad && Keyboard.current == null && Mouse.current == null &&
                (change == InputDeviceChange.Added || change == InputDeviceChange.Reconnected))
                activePad = pad;
        }

        private static void ObserveInput(InputEventPtr input, InputDevice device)
        {
            if (!GameCursor.ApplicationFocused || !(input.IsA<StateEvent>() || input.IsA<DeltaStateEvent>())) return;
            if (device is Gamepad pad)
            {
                if (pad == activePad) return;
                foreach (var control in input.EnumerateChangedControls(pad, .28f))
                {
                    if (!(control is ButtonControl) && control.parent != pad.leftStick && control.parent != pad.rightStick)
                        continue;
                    activePad = pad;
                    break;
                }
            }
            else if (activePad != null && device is Mouse mouse)
            {
                if ((mouse.delta.ReadValueFromEvent(input, out var motion) && motion.sqrMagnitude >= 1f) ||
                    (mouse.scroll.ReadValueFromEvent(input, out var scroll) && scroll.sqrMagnitude > .01f) ||
                    input.HasButtonPress())
                    activePad = null;
            }
            else if (activePad != null && device is Keyboard && input.HasButtonPress())
                activePad = null;
        }
    }
}
