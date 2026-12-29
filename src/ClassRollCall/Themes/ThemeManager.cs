using System;
using System.Windows;
using Microsoft.Win32;

namespace ClassRollCall.Themes
{
    public static class ThemeManager
    {
        private static ResourceDictionary _current;

        public static bool IsSystemDark()
        {
            try
            {
                using (RegistryKey key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (key == null) return false;
                    object value = key.GetValue("AppsUseLightTheme");
                    return value is int && (int)value == 0;
                }
            }
            catch (Exception)
            {
                // Windows 7/8 and restricted policies have no app theme value: use daylight colours.
                return false;
            }
        }

        public static void ApplySystemTheme()
        {
            Apply(IsSystemDark());
        }

        public static void Apply(bool dark)
        {
            var app = Application.Current;
            if (app == null) return;
            var next = new ResourceDictionary { Source = new Uri("pack://application:,,,/ClassRollCall;component/Themes/" + (dark ? "Dark.xaml" : "Light.xaml"), UriKind.Absolute) };
            if (_current != null) app.Resources.MergedDictionaries.Remove(_current);
            app.Resources.MergedDictionaries.Insert(0, next);
            _current = next;
        }
    }
}
