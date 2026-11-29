using System;

namespace DragynGames.Console
{
    /// <summary>
    /// Public access to the console window for game code: is it open, open/close it, react when it opens (e.g. pause
    /// gameplay input while the player types), and run commands from code.
    /// </summary>
    public static class DGConsole
    {
        private static ConsoleWindow _window;

        /// <summary>True when a console window exists in the scene (or persists across scenes).</summary>
        public static bool HasWindow => _window != null;

        /// <summary>True while the console window is shown.</summary>
        public static bool IsVisible => _window != null && _window.IsVisible;

        /// <summary>Raised when the console window opens (true) or closes (false).</summary>
        public static event Action<bool> OnVisibilityChanged;

        public static void Show() => _window?.SetVisible(true);

        public static void Hide() => _window?.SetVisible(false);

        public static void Toggle() => _window?.SetVisible(!IsVisible);

        /// <summary>
        /// Runs a command line exactly as if it was typed into the console (without the command prefix) and returns
        /// the console's reply: the command's return value, or an error message.
        /// </summary>
        public static string Execute(string commandLine)
        {
            return _window != null ? _window.Execute(commandLine) : "DG Console: no console window in the scene.";
        }

        internal static void Register(ConsoleWindow window)
        {
            if (_window == null)
            {
                _window = window;
            }
        }

        internal static void Unregister(ConsoleWindow window)
        {
            if (_window == window)
            {
                _window = null;
            }
        }

        internal static void RaiseVisibilityChanged(ConsoleWindow window, bool isVisible)
        {
            if (window == _window)
            {
                OnVisibilityChanged?.Invoke(isVisible);
            }
        }
    }
}
