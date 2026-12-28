using System.Reflection;
using System.Runtime.Versioning;
[assembly: TargetFramework(".NETFramework,Version=v4.8", FrameworkDisplayName = ".NET Framework 4.8")]
[assembly: AssemblyTitle(Declutr.App.Name)]
[assembly: AssemblyProduct(Declutr.App.Name)]
[assembly: AssemblyVersion(Declutr.App.Version)]

namespace Declutr
{
    static class App
    {
        // The name on every screen. To rename the app, change it here and in build.bat.
        public const string Name = "Declutr";
        public const string Version = "0.6";
    }
}
