using System.Diagnostics;
using System.Reflection;
using EraTW.Next.GEmuera;

internal static class Program
{
    private static int Main(string[] args)
    {
        if (args is ["--fixtures", var folder])
        {
            using var fixture = new MediaFixtures();
            Directory.CreateDirectory(folder);
            foreach (string format in FfmpegTools.Extensions)
                File.Copy(fixture.Clip(format[1..]), Path.Combine(folder, "sample" + format));
            foreach (string name in new[] { "bright", "dark" })
                File.Copy(fixture.Clip("mp4", name), Path.Combine(folder, name + ".mp4"));
            return 0;
        }
        if (Environment.GetEnvironmentVariable("ERATW_DECODER_TEST_HOST") == "1")
        {
            DecoderProcessChecks.Run();
            return 0;
        }
        int count = 0;
        foreach (var suite in typeof(Program).Assembly.GetTypes()
            .Where(type => type.Name.EndsWith("Checks", StringComparison.Ordinal))
            .OrderBy(type => type.Name))
        {
            var started = Stopwatch.StartNew();
            try
            {
                (suite.GetMethod("Run", BindingFlags.Public | BindingFlags.Static)
                    ?? throw new MissingMethodException(suite.Name, "Run")).Invoke(null, null);
            }
            catch (TargetInvocationException ex)
            {
                Console.Error.WriteLine($"FAIL {suite.Name}: {ex.InnerException}");
                return 1;
            }
            Console.WriteLine($"PASS {suite.Name} {started.ElapsedMilliseconds}ms");
            count++;
        }
        Console.WriteLine($"Frontend: {count} suites, 0 failures");
        return count > 0 ? 0 : 1;
    }

    public static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
}
