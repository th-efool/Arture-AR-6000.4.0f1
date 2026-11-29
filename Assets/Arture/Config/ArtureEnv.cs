namespace Arture.Config
{
    /// <summary>
    /// Holds the values generated from the project's <c>.env</c> (see <c>ArtureEnv.g.cs</c>, gitignored, written by
    /// Tools ▸ Arture ▸ Config ▸ Regenerate from .env). This file stays in git so a fresh clone compiles before
    /// .env exists. Read values through <see cref="ArtureEnvBinder"/>, not directly.
    /// </summary>
    public static partial class ArtureEnv
    {
    }
}
