using System;
using System.Threading;

namespace CodexWeeklyWidget
{
    internal static class ReadLive
    {
        public static int Main()
        {
            Console.OutputEncoding = new System.Text.UTF8Encoding(false);
            var result = Reader.Read(CancellationToken.None);
            Console.WriteLine("available_resets={0}",result.AvailableResets?.ToString() ?? "unknown");
            Console.WriteLine("state={0}, remaining={1}, reset_unix={2}, at={3:O}, time={4}",
                result.Status, result.Remaining, result.Reset?.ToUnixTimeSeconds(), result.Checked,
                result.TimeText(DateTimeOffset.UtcNow));
            return result.Status == State.Available ? 0 : 1;
        }
    }
}
