namespace Plantoir.Core.Assist;

/// <summary>
/// Whether this copy of Plantoir was built for development (#1036). Decided
/// when it is compiled: <c>publish.ps1</c> builds what a teacher installs as
/// Release, so no argument, setting, file or environment variable can turn an
/// installed copy into a development one.
/// </summary>
internal static class DevelopmentBuild
{
#if DEBUG
    internal const bool IsThisOne = true;
#else
    internal const bool IsThisOne = false;
#endif
}
