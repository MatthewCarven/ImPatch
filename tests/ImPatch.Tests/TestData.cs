namespace ImPatch.Tests;

/// <summary>Finds the test data that ships with the tests.</summary>
internal static class TestData
{
    /// <summary>A file under <c>Reference/</c>, which the build copies beside
    /// the test assembly.</summary>
    public static string Reference(string name) => Path.Combine(AppContext.BaseDirectory, "Reference", name);
}
