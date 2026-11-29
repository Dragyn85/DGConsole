using System;
using System.Collections.Generic;

namespace DragynGames.Commands
{
    /// <summary>
    /// Lets a game decide which objects a command on a given type runs on, instead of "every object of that type".
    /// Typical use in a multiplayer game, where every player's copy has the same components:
    /// <code>ConsoleTargets.RegisterResolver(typeof(PlayerInventory), () => new object[] { LocalPlayer.Inventory });</code>
    /// A resolver for a base type also applies to derived types. Commands that name an object with "@name" ignore it,
    /// and the resolver runs each time the command runs, so it can return whatever is current.
    /// </summary>
    public static class ConsoleTargets
    {
        private static readonly Dictionary<Type, Func<IEnumerable<object>>> Resolvers =
            new Dictionary<Type, Func<IEnumerable<object>>>();

        public static void RegisterResolver(Type type, Func<IEnumerable<object>> resolver)
        {
            if (type == null || resolver == null)
            {
                throw new ArgumentNullException(type == null ? nameof(type) : nameof(resolver));
            }

            Resolvers[type] = resolver;
        }

        public static void UnregisterResolver(Type type)
        {
            if (type != null)
            {
                Resolvers.Remove(type);
            }
        }

        internal static bool TryResolve(Type type, out IEnumerable<object> targets)
        {
            for (Type current = type; current != null; current = current.BaseType)
            {
                if (Resolvers.TryGetValue(current, out Func<IEnumerable<object>> resolver))
                {
                    targets = resolver() ?? Array.Empty<object>();
                    return true;
                }
            }

            targets = null;
            return false;
        }
    }
}
