// A program that takes too much on purpose, so the tests have a real culprit. Hog.exe <seconds> <threads>
using System;
using System.Diagnostics;
using System.Reflection;
using System.Threading;

[assembly: AssemblyTitle("Hungry Hog")]

static class Hog
{
    static void Main(string[] args)
    {
        // It only takes what nobody else wants, so the PC stays usable while the tests run.
        Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.Idle;
        var end = DateTime.UtcNow.AddSeconds(int.Parse(args[0]));
        for (int i = 0; i < int.Parse(args[1]); i++) new Thread(() => { double x = 1; while (DateTime.UtcNow < end) for (int k = 0; k < 100000; k++) x = Math.Sqrt(x + k); }).Start();
    }
}
