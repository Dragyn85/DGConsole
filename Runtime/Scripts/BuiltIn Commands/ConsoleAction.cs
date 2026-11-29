using System;

namespace DragynGames.Commands
{
    /// <summary>Which objects a command on a MonoBehaviour runs on when no "@name" is given.</summary>
    public enum ConsoleTargetMode
    {
        /// <summary>Every active object with the component (default, the original behaviour).</summary>
        All,

        /// <summary>Only the first active object found.</summary>
        First,
    }

    [AttributeUsage(AttributeTargets.Method, Inherited = false, AllowMultiple = true)]
    public class ConsoleActionAttribute : Attribute
    {
        public string Command { get; set; }
        public string Description { get; set; }
        public string[] ParameterNames { get; set; }

        /// <summary>
        /// For commands on MonoBehaviours: run on all active objects of the type or only the first. Ignored when the
        /// command names an object with "@name" or a <see cref="ConsoleTargets"/> resolver is registered for the type.
        /// </summary>
        public ConsoleTargetMode Target { get; set; } = ConsoleTargetMode.All;

        public ConsoleActionAttribute()
        {
        }

        public ConsoleActionAttribute(string command, string description, params string[] parameterNames)
        {
            Command = command;
            Description = description;
            ParameterNames = parameterNames;
        }
    }
}
