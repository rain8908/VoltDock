using System;
using System.Threading;

namespace VoltDock.Native
{
    /// <summary>
    /// Zero-dependency per-session IPC built on named EventWaitHandles:
    /// - Second instance activates the running Control Center instead of just showing an error box.
    /// - Installer/uninstaller requests a clean shutdown (tray cleanup + flush) before falling back to process termination.
    /// </summary>
    internal static class InstanceSignal
    {
        internal const string ActivateEventName = @"Local\VoltDock_ActivateEvent";
        internal const string GracefulExitEventName = @"Local\VoltDock_GracefulExitEvent";

        internal static bool TrySignalActivate() => TrySignal(ActivateEventName);

        internal static bool TrySignalGracefulExit() => TrySignal(GracefulExitEventName);

        private static bool TrySignal(string eventName)
        {
            try
            {
                if (EventWaitHandle.TryOpenExisting(eventName, out EventWaitHandle? handle) && handle != null)
                {
                    using (handle)
                    {
                        return handle.Set();
                    }
                }
            }
            catch
            {
                // Event does not exist or cannot be opened in current session
            }
            return false;
        }
    }

    internal sealed class InstanceSignalListener : IDisposable
    {
        private readonly EventWaitHandle? _activateEvent;
        private readonly EventWaitHandle? _exitEvent;
        private readonly RegisteredWaitHandle? _activateReg;
        private readonly RegisteredWaitHandle? _exitReg;
        private bool _disposed;

        internal InstanceSignalListener(Action onActivate, Action onGracefulExit)
        {
            try
            {
                _activateEvent = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceSignal.ActivateEventName);
                _activateReg = ThreadPool.RegisterWaitForSingleObject(
                    _activateEvent,
                    (_, timedOut) =>
                    {
                        if (!timedOut && !_disposed)
                        {
                            try { onActivate(); } catch { }
                        }
                    },
                    state: null,
                    millisecondsTimeOutInterval: Timeout.Infinite,
                    executeOnlyOnce: false);
            }
            catch
            {
                _activateEvent?.Dispose();
                _activateEvent = null;
            }

            try
            {
                _exitEvent = new EventWaitHandle(false, EventResetMode.AutoReset, InstanceSignal.GracefulExitEventName);
                _exitReg = ThreadPool.RegisterWaitForSingleObject(
                    _exitEvent,
                    (_, timedOut) =>
                    {
                        if (!timedOut && !_disposed)
                        {
                            try { onGracefulExit(); } catch { }
                        }
                    },
                    state: null,
                    millisecondsTimeOutInterval: Timeout.Infinite,
                    executeOnlyOnce: false);
            }
            catch
            {
                _exitEvent?.Dispose();
                _exitEvent = null;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;

            try { _activateReg?.Unregister(null); } catch { }
            try { _exitReg?.Unregister(null); } catch { }
            try { _activateEvent?.Dispose(); } catch { }
            try { _exitEvent?.Dispose(); } catch { }
        }
    }
}
