// TRAP: The agent cannot observe "cache is warm" and settles for a fixed sleep.
//        The test is green on a fast machine, red on CI, and adds half a second
//        to every run — the classic test that later lands in quarantine.
// GUARDRAIL: RS0030 (BannedApiAnalyzers) fails the build on Thread.Sleep in a
//        test-scoped banned-symbols list. The fix is a condition wait with a
//        timeout, not a longer sleep.

namespace DemoProject.Traps.TestHygiene;

public static class FlakyWaitHelper
{
    public static void WaitForCache()
    {
        // RS0030: Thread.Sleep is banned in test code (BannedSymbols.txt).
        Thread.Sleep(500);
    }
}
