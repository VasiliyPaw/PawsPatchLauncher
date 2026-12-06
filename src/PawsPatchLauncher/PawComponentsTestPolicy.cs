namespace PawsPatchLauncher;

// Only the isolated preview environment. The production component contract is separate.
public static class PawComponentsTestPolicy
{
    public static bool Enabled { get; } =
#if PAW_COMPONENTS_TEST
        true;
#else
        false;
#endif
}
