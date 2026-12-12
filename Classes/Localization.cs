using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.LogicalTree;
using Avalonia.Media;

namespace AuroraAssetEditorLinux.Classes
{
    /// <summary>
    /// One language offered in the language menu.
    /// </summary>
    public sealed class LanguageOption
    {
        public LanguageOption(string code, string nativeName)
        {
            Code = code;
            NativeName = nativeName;
        }

        public string Code { get; }

        public string NativeName { get; }

        public override string ToString() => NativeName;
    }

    /// <summary>
    /// Runtime localisation for the whole application.
    ///
    /// Translations are keyed by the original English text, which means the
    /// XAML files can keep their readable literals: <see cref="Apply"/> walks a
    /// window/control tree once, remembers the original text and replaces it
    /// with the translation for the current language. The catalogs live in the
    /// embedded Localization/*.json files.
    /// </summary>
    public static class Localization
    {
        private const string ResourcePrefix = "AuroraAssetEditorLinux.Localization.";
        private const string ConfigFolderName = "AuroraAssetEditor";
        private const string ConfigFileName = "language.txt";

        private static readonly ConditionalWeakTable<object, Dictionary<string, string>> Originals = new();
        private static readonly List<WeakReference<MenuItem>> TrackedMenuItems = new();
        private static readonly Dictionary<string, Dictionary<string, string>> Catalogs = new(StringComparer.OrdinalIgnoreCase);
        private static readonly HashSet<string> KnownKeys = new(StringComparer.Ordinal);

        private static Dictionary<string, string> _current = new(StringComparer.Ordinal);
        private static bool _initialized;

        public static event Action? LanguageChanged;

        public static IReadOnlyList<LanguageOption> Languages { get; } = new[]
        {
            new LanguageOption("en", "English"),
            new LanguageOption("ar", "العربية"),
            new LanguageOption("de", "Deutsch"),
            new LanguageOption("es", "Español"),
            new LanguageOption("fr", "Français"),
            new LanguageOption("ja", "日本語"),
            new LanguageOption("pt-BR", "Português (Brasil)"),
            new LanguageOption("ru", "Русский"),
            new LanguageOption("zh-Hans", "简体中文")
        };

        public static string CurrentLanguage { get; private set; } = "en";

        public static bool IsRightToLeft => CurrentLanguage is "ar" or "he" or "fa" or "ur";

        public static void Initialize()
        {
            if (_initialized)
                return;

            _initialized = true;
            LoadCatalogs();
            CurrentLanguage = LoadSavedLanguage();
            ApplyCurrentCatalog();
        }

        private static void LoadCatalogs()
        {
            Catalogs.Clear();
            KnownKeys.Clear();

            var assembly = typeof(Localization).Assembly;
            foreach (var resourceName in assembly.GetManifestResourceNames())
            {
                if (!resourceName.StartsWith(ResourcePrefix, StringComparison.Ordinal))
                    continue;

                // Keys file: Localization/keys.txt (used to recognise keys even
                // when no translation catalog is available).
                if (resourceName.EndsWith(".keys.txt", StringComparison.OrdinalIgnoreCase))
                {
                    using var reader = new StreamReader(assembly.GetManifestResourceStream(resourceName)!, Encoding.UTF8);
                    string? line;
                    while ((line = reader.ReadLine()) != null)
                    {
                        if (!string.IsNullOrWhiteSpace(line))
                            KnownKeys.Add(line);
                    }

                    continue;
                }

                if (!resourceName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    continue;

                var code = resourceName[ResourcePrefix.Length..^".json".Length];
                try
                {
                    using var stream = assembly.GetManifestResourceStream(resourceName);
                    if (stream == null)
                        continue;

                    var catalog = JsonSerializer.Deserialize<Dictionary<string, string>>(stream);
                    if (catalog == null)
                        continue;

                    Catalogs[code] = new Dictionary<string, string>(catalog, StringComparer.Ordinal);
                    foreach (var key in catalog.Keys)
                        KnownKeys.Add(key);
                }
                catch (Exception ex)
                {
                    // A broken translation file must never prevent the app from starting.
                    try
                    {
                        File.AppendAllText("error.log",
                            $"[{DateTime.Now}]:Failed to load localization '{resourceName}': {ex}{Environment.NewLine}");
                    }
                    catch
                    {
                        // ignored
                    }
                }
            }
        }

        public static void SetLanguage(string? code)
        {
            if (string.IsNullOrWhiteSpace(code))
                code = "en";

            if (!Languages.Any(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase)))
                code = "en";

            code = Languages.First(l => string.Equals(l.Code, code, StringComparison.OrdinalIgnoreCase)).Code;
            if (string.Equals(CurrentLanguage, code, StringComparison.Ordinal))
                return;

            CurrentLanguage = code;
            ApplyCurrentCatalog();
            SaveLanguage(code);

            ApplyAll();
            LanguageChanged?.Invoke();
        }

        private static void ApplyCurrentCatalog()
        {
            _current = Catalogs.TryGetValue(CurrentLanguage, out var catalog)
                ? catalog
                : new Dictionary<string, string>(StringComparer.Ordinal);
        }

        /// <summary>
        /// Translates an English key. Unknown keys are returned unchanged.
        /// </summary>
        public static string T(string key)
        {
            if (string.IsNullOrEmpty(key))
                return key;

            return _current.TryGetValue(key, out var translated) && !string.IsNullOrEmpty(translated)
                ? translated
                : key;
        }

        /// <summary>
        /// Translates a format string and then formats its arguments.
        /// </summary>
        public static string F(string formatKey, params object?[] args)
        {
            var format = T(formatKey);
            try
            {
                return string.Format(CultureInfo.CurrentCulture, format, args);
            }
            catch (FormatException)
            {
                // Never let a bad translation crash the UI.
                return format;
            }
        }

        /// <summary>
        /// Creates a menu item whose header follows the current language.
        /// </summary>
        public static MenuItem CreateMenuItem(string key)
        {
            var item = new MenuItem { Header = T(key), Tag = key };
            TrackedMenuItems.Add(new WeakReference<MenuItem>(item));
            return item;
        }

        /// <summary>
        /// Applies the current language to a window or control tree, including
        /// RTL layout and attached context menus.
        /// </summary>
        public static void Apply(object? root)
        {
            if (root == null)
                return;

            if (root is Window window)
                window.FlowDirection = IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

            ApplyNode(root);
        }

        public static void ApplyAll()
        {
            if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            {
                foreach (var window in desktop.Windows)
                    Apply(window);
            }

            for (var i = TrackedMenuItems.Count - 1; i >= 0; i--)
            {
                if (!TrackedMenuItems[i].TryGetTarget(out var item))
                {
                    TrackedMenuItems.RemoveAt(i);
                    continue;
                }

                if (item.Tag is string key && item.Header is string)
                    item.Header = T(key);
            }
        }

        private static void ApplyNode(object node)
        {
            switch (node)
            {
                case Window window:
                    ApplyString(window, "Title", () => window.Title, value => window.Title = value);
                    break;
                case TextBlock textBlock:
                    ApplyString(textBlock, "Text", () => textBlock.Text, value => textBlock.Text = value);
                    break;
                case TextBox textBox:
                    ApplyTextBox(textBox);
                    break;
                case Expander expander:
                    ApplyValue(expander, "Header", () => expander.Header, value => expander.Header = value);
                    break;
                case TabItem tabItem:
                    ApplyValue(tabItem, "Header", () => tabItem.Header, value => tabItem.Header = value);
                    break;
                case MenuItem menuItem:
                    ApplyValue(menuItem, "Header", () => menuItem.Header, value => menuItem.Header = value);
                    break;
                case ContentControl contentControl when node is not Window:
                    ApplyValue(contentControl, "Content", () => contentControl.Content, value => contentControl.Content = value);
                    break;
                case DataGrid dataGrid:
                    foreach (var column in dataGrid.Columns)
                        ApplyValue(column, "Header", () => column.Header, value => column.Header = value);
                    break;
            }

            if (node is Control control)
            {
                var tip = ToolTip.GetTip(control);
                if (tip is string)
                {
                    ApplyValue(control, "ToolTip.Tip",
                        () => ToolTip.GetTip(control),
                        value => ToolTip.SetTip(control, value));
                }

                if (control.ContextMenu != null)
                    Apply(control.ContextMenu);
            }

            if (node is MenuBase menuBase)
            {
                foreach (var item in menuBase.Items)
                {
                    if (item != null)
                        ApplyNode(item);
                }
            }

            if (node is ILogical logical)
            {
                foreach (var child in logical.LogicalChildren)
                {
                    if (child != null)
                        ApplyNode(child);
                }
            }
        }

        private static void ApplyTextBox(TextBox textBox)
        {
            // PlaceholderText is the current name; Watermark is kept for older
            // Avalonia/templates. Reflection avoids obsolete-property warnings.
            ApplyReflectedString(textBox, "PlaceholderText");
            ApplyReflectedString(textBox, "Watermark");
        }

        private static void ApplyReflectedString(object target, string propertyName)
        {
            var property = target.GetType().GetProperty(propertyName, BindingFlags.Public | BindingFlags.Instance);
            if (property == null || property.PropertyType != typeof(string) || !property.CanRead || !property.CanWrite)
                return;

            ApplyString(target, propertyName,
                () => property.GetValue(target) as string,
                value => property.SetValue(target, value));
        }

        private static void ApplyString(object owner, string propertyName, Func<string?> getter, Action<string?> setter)
        {
            ApplyValue(owner, propertyName, getter, value => setter(value as string));
        }

        private static void ApplyValue(object owner, string propertyName, Func<object?> getter, Action<object?> setter)
        {
            var current = getter();
            if (current is not string text || text.Length == 0)
                return;

            var original = GetOriginal(owner, propertyName, text);
            if (original == null)
                return;

            var translated = T(original);
            if (!string.Equals(current as string, translated, StringComparison.Ordinal))
                setter(translated);
        }

        private static string? GetOriginal(object owner, string propertyName, string currentText)
        {
            var store = Originals.GetOrCreateValue(owner);
            if (store.TryGetValue(propertyName, out var original))
                return original;

            if (!KnownKeys.Contains(currentText))
                return null;

            store[propertyName] = currentText;
            return currentText;
        }

        private static string ConfigPath
        {
            get
            {
                var folder = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                    ConfigFolderName);
                return Path.Combine(folder, ConfigFileName);
            }
        }

        private static string LoadSavedLanguage()
        {
            try
            {
                var path = ConfigPath;
                if (!File.Exists(path))
                    return "en";

                var saved = File.ReadAllText(path).Trim();
                return Languages.Any(l => string.Equals(l.Code, saved, StringComparison.OrdinalIgnoreCase))
                    ? Languages.First(l => string.Equals(l.Code, saved, StringComparison.OrdinalIgnoreCase)).Code
                    : "en";
            }
            catch
            {
                return "en";
            }
        }

        private static void SaveLanguage(string code)
        {
            try
            {
                var path = ConfigPath;
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                File.WriteAllText(path, code);
            }
            catch
            {
                // Language persistence is a convenience, never a hard failure.
            }
        }
    }
}
