using System;
using System.Collections.Generic;

namespace Shift.Core
{
    /// <summary>
    /// Minimal service registry. Systems depend on interfaces (INetworkService, IBackendService…)
    /// and look them up here, so gameplay code never references UI buttons or Photon types directly.
    /// Tests register fakes with the same call.
    /// </summary>
    public static class Services
    {
        private static readonly Dictionary<Type, object> Registry = new Dictionary<Type, object>();

        public static void Register<T>(T service) where T : class
        {
            Registry[typeof(T)] = service ?? throw new ArgumentNullException(nameof(service));
        }

        public static T Get<T>() where T : class
        {
            if (Registry.TryGetValue(typeof(T), out var s)) return (T)s;
            throw new InvalidOperationException($"Service {typeof(T).Name} has not been registered.");
        }

        public static bool TryGet<T>(out T service) where T : class
        {
            if (Registry.TryGetValue(typeof(T), out var s)) { service = (T)s; return true; }
            service = null;
            return false;
        }

        public static void Unregister<T>() where T : class => Registry.Remove(typeof(T));

        public static void Clear() => Registry.Clear();
    }
}
