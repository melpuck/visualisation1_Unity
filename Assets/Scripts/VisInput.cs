using UnityEngine;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem;
#endif

/// Small keyboard helper used by StemPlayer, MatrixVisualizer and CameraOrbitControls.
public static class VisInput
{
    /// True on the frame the key is pressed.
    public static bool Pressed(KeyCode code)
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return false;
        var key = Map(code);
        return key != Key.None && kb[key].wasPressedThisFrame;
#else
        return Input.GetKeyDown(code);
#endif
    }

    /// True while the key is held down.
    public static bool Held(KeyCode code)
    {
#if ENABLE_INPUT_SYSTEM
        var kb = Keyboard.current;
        if (kb == null) return false;
        var key = Map(code);
        return key != Key.None && kb[key].isPressed;
#else
        return Input.GetKey(code);
#endif
    }

#if ENABLE_INPUT_SYSTEM
    // Turns an old KeyCode into the matching key of the new Input System.
    static Key Map(KeyCode code)
    {
        if (code >= KeyCode.A && code <= KeyCode.Z) return Key.A + (code - KeyCode.A);
        switch (code)
        {
            case KeyCode.UpArrow: return Key.UpArrow;
            case KeyCode.DownArrow: return Key.DownArrow;
            case KeyCode.LeftArrow: return Key.LeftArrow;
            case KeyCode.RightArrow: return Key.RightArrow;
            case KeyCode.LeftBracket: return Key.LeftBracket;
            case KeyCode.RightBracket: return Key.RightBracket;
            case KeyCode.Comma: return Key.Comma;
            case KeyCode.Period: return Key.Period;
            case KeyCode.LeftShift: return Key.LeftShift;
            default: return Key.None;
        }
    }
#endif
}
