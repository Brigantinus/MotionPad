using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Shared
{
    public static class Globalization
    {
        private static Data _data;
        private static int _selectedLanguage;

        public struct Data
        {
            public bool hasData;
            public string[] languages;
            public string[] cultures;
            public Dictionary<string, string[]> translations;
        }
        
        public static void SetText(Data data)
        {
            _data = data;
        }

        public static void SetSelectedLanguage(int index)
        {
            // Without translation data (e.g. lang.json missing), stay on the built-in English text.
            if (_data.languages == null || _data.cultures == null)
            {
                return;
            }

            if (index >= 0 && index < _data.languages.Length)
            {
                _selectedLanguage = index;
            }

            if (index >= 0 && index < _data.cultures.Length)
            {
                Thread.CurrentThread.CurrentCulture = new CultureInfo(_data.cultures[index]);
                Thread.CurrentThread.CurrentUICulture = new CultureInfo(_data.cultures[index]);
            }
        }

        public static string[] GetAvailableLanguages()
        {
            return _data.languages;
        }

        private static void OnElementLoaded(object sender, RoutedEventArgs e)
        {
            (sender as FrameworkElement).Loaded -= OnElementLoaded;
            ApplyTranslations(sender as DependencyObject);
        }

        /// <summary>
        /// Translates every element with a Uid under <paramref name="target"/>: its text (key = Uid)
        /// and, if a "&lt;Uid&gt;_Tip" key exists, its tooltip. Walks both the visual and the logical
        /// tree, so content that is collapsed or not templated yet (hidden pages, card rows,
        /// expander content) is translated too.
        /// </summary>
        public static void ApplyTranslations(DependencyObject target)
        {
            ApplyTranslations(target, new HashSet<DependencyObject>());
        }

        private static void ApplyTranslations(DependencyObject target, HashSet<DependencyObject> visited)
        {
            if (target == null || !visited.Add(target))
                return;

            var element = target as UIElement;

            if (element == null)
            {
                // Non-UI logical nodes (e.g. content objects) can still have UI children.
                foreach (var logicalChild in LogicalTreeHelper.GetChildren(target))
                {
                    ApplyTranslations(logicalChild as DependencyObject, visited);
                }
                return;
            }

            if (!string.IsNullOrEmpty(element.Uid))
            {
                string tipKey = element.Uid + "_Tip";
                if (element is FrameworkElement tipTarget && _data.hasData && _data.translations.ContainsKey(tipKey))
                {
                    tipTarget.ToolTip = Translate(tipKey);
                }

                if (element is TextBlock)
                {
                    ((TextBlock)element).Text = Translate(element.Uid);
                }
                else if (element is TextBox)
                {
                    ((TextBox)element).Text = Translate(element.Uid);
                }
                else if (element is GroupBox)
                {
                    ((GroupBox)element).Header = Translate(element.Uid);
                }
                else if (element is Window)
                {
                    ((Window)element).Title = Translate(element.Uid);
                }
                else if (element is ContentControl)
                {
                    ((ContentControl)element).Content = Translate(element.Uid);
                }
                else if (element is MenuItem)
                {
                    ((MenuItem)element).Header = Translate(element.Uid);
                }
            }

            if (element is FrameworkElement && ((FrameworkElement)element).ContextMenu != null)
            {
                foreach (var item in ((FrameworkElement)element).ContextMenu.Items)
                {
                    ApplyTranslations(item as DependencyObject, visited);
                }
            }

            if (element is ComboBox)
            {
                foreach (var child in ((ComboBox) element).Items)
                {
                    ApplyTranslations(child as DependencyObject, visited);
                }
            }

            int childCount = VisualTreeHelper.GetChildrenCount(target);

            for (int i = 0; i < childCount; i++)
            {
                ApplyTranslations(VisualTreeHelper.GetChild(target, i), visited);
            }

            foreach (var logicalChild in LogicalTreeHelper.GetChildren(target))
            {
                ApplyTranslations(logicalChild as DependencyObject, visited);
            }
        }

        private static void E_IsVisibleChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            (sender as FrameworkElement).IsVisibleChanged -= E_IsVisibleChanged;
            ApplyTranslations(sender as DependencyObject);
        }

        public static void ApplyTranslations(ContextMenu menu)
        {
            foreach (var item in menu.Items)
            {
                if (item is DependencyObject)
                {
                    ApplyTranslations(item as DependencyObject);
                }
            }
        }

        public static string Translate(string key)
        {
            if (_data.hasData && _data.translations.TryGetValue(key, out string[] translations))
            {
                string result = translations[_selectedLanguage];

                // Default to English if translation is missing
                if (string.IsNullOrEmpty(result))
                {
                    return translations[0];
                }

                return result;
            }

            return key;
        }

        public static string TranslateFormat(string key, params object[] args)
        {
            return string.Format(Translate(key), args);
        }
    }
}
