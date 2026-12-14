#nullable enable
using Duelverse.WindBotCore;

namespace Duelverse.WindBotWorker;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args.Length != 1) return Fail("Usage: Duelverse.WindBotWorker <cards.cdb>");
        try
        {
            using var session = new WindBotSession(args[0]);
            Console.Out.WriteLine("READY\tWindBot-Ignite\t1");
            Console.Out.Flush();
            string? payload;
            while ((payload = Console.ReadLine()) != null)
            {
                try
                {
                    var request = WireRequest.Parse(Convert.FromBase64String(payload).Let(System.Text.Encoding.UTF8.GetString));
                    Console.Out.WriteLine(session.Decide(request).ToWire());
                }
                catch (Exception exception)
                {
                    Console.Out.WriteLine("ERR\t" + exception.ToString().Replace('\t', ' ').Replace('\r', ' ').Replace('\n', ' '));
                }
                Console.Out.Flush();
            }
            return 0;
        }
        catch (Exception exception)
        {
            return Fail(exception.ToString());
        }
    }

    private static int Fail(string message)
    {
        Console.Error.WriteLine(message);
        return 1;
    }
}

internal static class Functional
{
    public static TResult Let<T, TResult>(this T value, Func<T, TResult> selector) => selector(value);
}
