using System;
using System.Reflection;

namespace ClassRollCall
{
    public static class AppInfo
    {
        public const string DisplayName = "班级随机点名器";
        public const string Author = "扶风";

        public const string GitHubUrl = "https://github.com/FuFeng2011/banji-suiji-dianmingqi";

        public static string Version
        {
            get
            {
                var attributes = typeof(AppInfo).Assembly.GetCustomAttributes(typeof(AssemblyInformationalVersionAttribute), false);
                if (attributes.Length > 0) return ((AssemblyInformationalVersionAttribute)attributes[0]).InformationalVersion;
                return typeof(AppInfo).Assembly.GetName().Version.ToString();
            }
        }
    }
}