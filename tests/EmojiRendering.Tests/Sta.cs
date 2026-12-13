using System.Runtime.ExceptionServices;

namespace EmojiRendering.Tests
{
    /// <summary>Runs WPF code on a fresh STA thread, as xUnit test threads are MTA.</summary>
    internal static class Sta
    {
        public static void Run(Action action)
        {
            ExceptionDispatchInfo? error = null;
            var thread = new Thread(() =>
            {
                try { action(); }
                catch (Exception ex) { error = ExceptionDispatchInfo.Capture(ex); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            error?.Throw();
        }
    }
}
