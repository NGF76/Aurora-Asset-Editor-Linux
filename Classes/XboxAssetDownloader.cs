using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using System.Xml.Linq;

namespace AuroraAssetEditorLinux.Classes
{
    /// <summary>
    /// Reads Xbox 360 title information and artwork from the Xbox Live catalog feed.
    /// The catalog exposes the icon, banner, background and screenshot images that
    /// Aurora stores inside its asset files.
    /// </summary>
    internal class XboxAssetDownloader
    {
        private const string CatalogUrlFormat =
            "http://catalog-cdn.xboxlive.com/Catalog/Catalog.asmx/Query" +
            "?methodName=FindGames" +
            "&Names=Locale&Values={0}" +
            "&Names=LegalLocale&Values={0}" +
            "&Names=Store&Values=1" +
            "&Names=PageSize&Values=100" +
            "&Names=PageNum&Values=1" +
            "&Names=DetailView&Values=5" +
            "&Names=OfferFilterLevel&Values=1" +
            "&Names=MediaIds&Values=66acd000-77fe-1000-9115-d802{1:X8}" +
            "&Names=UserTypes&Values=2" +
            "&Names=MediaTypes&Values=1" +
            "&Names=MediaTypes&Values=21" +
            "&Names=MediaTypes&Values=23" +
            "&Names=MediaTypes&Values=37" +
            "&Names=MediaTypes&Values=46";

        public static EventHandler<StatusArgs>? StatusChanged;

        internal static void SendStatusChanged(string format, params object?[] args)
        {
            var handler = StatusChanged;
            if (handler == null)
                return;

            try
            {
                handler.Invoke(null, new StatusArgs(Localization.F(format, args)));
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError(ex, "XboxAssetDownloader.SendStatusChanged");
            }
        }

        public XboxTitleInfo[] GetTitleInfo(uint titleId, XboxLocale locale)
        {
            return new[] { XboxTitleInfo.FromTitleId(titleId, locale) };
        }

        /// <summary>
        /// Locales supported by the Xbox 360 marketplace. The locale decides which
        /// localised artwork the catalog returns.
        /// </summary>
        public static XboxLocale[] GetLocales()
        {
            var ret = new List<XboxLocale>
            {
                new("es-AR", "Argentina - Español"),
                new("pt-BR", "Brasil - Português"),
                new("en-CA", "Canada - English"),
                new("fr-CA", "Canada - Français"),
                new("es-CL", "Chile - Español"),
                new("es-CO", "Colombia - Español"),
                new("es-MX", "México - Español"),
                new("en-US", "United States - English"),
                new("nl-BE", "België - Nederlands"),
                new("fr-BE", "Belgique - Français"),
                new("cs-CZ", "Česká Republika - Čeština"),
                new("da-DK", "Danmark - Dansk"),
                new("de-DE", "Deutschland - Deutsch"),
                new("es-ES", "España - Español"),
                new("fr-FR", "France - Français"),
                new("en-IE", "Ireland - English"),
                new("it-IT", "Italia - Italiano"),
                new("hu-HU", "Magyarország - Magyar"),
                new("nl-NL", "Nederland - Nederlands"),
                new("nb-NO", "Norge - Norsk bokmål"),
                new("de-AT", "Österreich - Deutsch"),
                new("pl-PL", "Polska - Polski"),
                new("pt-PT", "Portugal - Português"),
                new("de-CH", "Schweiz - Deutsch"),
                new("sk-SK", "Slovensko - Slovenčina"),
                new("fr-CH", "Suisse - Français"),
                new("fi-FI", "Suomi - Suomi"),
                new("sv-SE", "Sverige - Svenska"),
                new("en-GB", "United Kingdom - English"),
                new("el-GR", "Ελλάδα - Ελληνικά"),
                new("ru-RU", "Россия - Русский"),
                new("en-AU", "Australia - English"),
                new("en-HK", "Hong Kong SAR / Macao SAR - English"),
                new("en-IN", "India - English"),
                new("id-ID", "Indonesia - Bahasa Indonesia"),
                new("en-MY", "Malaysia - English"),
                new("en-NZ", "New Zealand - English"),
                new("en-PH", "Philippines - English"),
                new("en-SG", "Singapore - English"),
                new("vi-VN", "Việt Nam - Tiếng việt"),
                new("th-TH", "ไทย - ไทย"),
                new("ko-KR", "대한민국 - 한국어"),
                new("zh-CN", "中国 - 中文"),
                new("zh-TW", "台灣 - 繁體中文"),
                new("ja-JP", "日本 - 日本語"),
                new("zh-HK", "香港特別行政區/澳門特別行政區 - 繁體中文"),
                new("en-ZA", "South Africa - English"),
                new("tr-TR", "Türkiye - Türkçe"),
                new("he-IL", "ישראל - עברית"),
                new("ar-AE", "الإمارات العربية المتحدة - العربية"),
                new("ar-SA", "المملكة العربية السعودية - العربية")
            };

            ret.Sort((l1, l2) => string.CompareOrdinal(l1.ToString(), l2.ToString()));
            return ret.ToArray();
        }

        public static Task<XboxLocale[]> GetLocalesAsync()
        {
            return Task.FromResult(GetLocales());
        }

        internal static string BuildCatalogUrl(uint titleId, string locale)
        {
            return string.Format(CultureInfo.InvariantCulture, CatalogUrlFormat, locale, titleId);
        }
    }

    public class XboxLocale
    {
        public readonly string Locale;
        private readonly string _name;

        public XboxLocale(string locale, string name)
        {
            Locale = locale;
            _name = name;
        }

        public override string ToString()
        {
            return $"{_name} [ {Locale} ]";
        }
    }

    public class XboxTitleInfo
    {
        public string Title { get; private set; } = string.Empty;
        public string TitleId { get; private set; } = string.Empty;
        public string Locale { get; private set; } = string.Empty;
        public XboxAssetInfo[] AssetsInfo { get; private set; } = Array.Empty<XboxAssetInfo>();

        public static XboxTitleInfo FromTitleId(uint titleId, XboxLocale locale)
        {
            var ret = new XboxTitleInfo
            {
                TitleId = titleId.ToString("X08", CultureInfo.InvariantCulture),
                Locale = locale.Locale
            };

            try
            {
                XboxAssetDownloader.SendStatusChanged("Downloading title/asset information...");
                using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
                var url = XboxAssetDownloader.BuildCatalogUrl(titleId, locale.Locale);
                var data = client.GetByteArrayAsync(url).GetAwaiter().GetResult();
                using var stream = new MemoryStream(data);
                ParseCatalog(stream, ret);
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError(ex, $"XboxTitleInfo.FromTitleId({ret.TitleId})");
            }

            if (string.IsNullOrEmpty(ret.Title))
                ret.Title = ret.TitleId;

            return ret;
        }

        private static void ParseCatalog(Stream xmlData, XboxTitleInfo titleInfo)
        {
            XboxAssetDownloader.SendStatusChanged("Parsing title/asset information...");

            var document = XDocument.Load(xmlData);
            var entry = document.Descendants()
                .FirstOrDefault(e => e.Name.LocalName == "entry");
            if (entry == null)
                return;

            var fullTitle = ChildByLocalName(entry, "media") is { } media
                ? ChildByLocalName(media, "fullTitle")?.Value
                : null;
            titleInfo.Title = string.IsNullOrWhiteSpace(fullTitle)
                ? ChildByLocalName(entry, "title")?.Value ?? string.Empty
                : fullTitle;

            var assets = new List<XboxAssetInfo>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            // Icon, banner and background images.
            var images = ChildByLocalName(entry, "images");
            if (images != null)
            {
                foreach (var image in images.Elements().Where(e => e.Name.LocalName == "image"))
                {
                    var relationship = ChildByLocalName(image, "relationshipType")?.Value;
                    var url = ChildByLocalName(image, "fileUrl")?.Value;
                    if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var uri))
                        continue;

                    var type = relationship switch
                    {
                        "15" or "23" => XboxAssetType.Icon,
                        "25" => XboxAssetType.Background,
                        "27" => XboxAssetType.Banner,
                        _ => (XboxAssetType?)null
                    };

                    if (type == null || !seen.Add(uri.AbsoluteUri))
                        continue;

                    assets.Add(new XboxAssetInfo(uri, type.Value, titleInfo));
                }
            }

            // Screenshots live in their own slide show list.
            var slideShows = ChildByLocalName(entry, "slideShows");
            if (slideShows != null)
            {
                foreach (var fileUrl in slideShows.Descendants().Where(e => e.Name.LocalName == "fileUrl"))
                {
                    if (!Uri.TryCreate(fileUrl.Value, UriKind.Absolute, out var uri) || !seen.Add(uri.AbsoluteUri))
                        continue;

                    assets.Add(new XboxAssetInfo(uri, XboxAssetType.Screenshot, titleInfo));
                }
            }

            titleInfo.AssetsInfo = assets.ToArray();
            XboxAssetDownloader.SendStatusChanged("Found {0} asset(s) for {1}", assets.Count, titleInfo.Title);
        }

        private static XElement? ChildByLocalName(XContainer parent, string name)
        {
            return parent.Elements().FirstOrDefault(e => e.Name.LocalName == name);
        }

        public class XboxAsset
        {
            public XboxAsset(Image<Rgba32> image, XboxAssetType assetType)
            {
                Image = image;
                AssetType = assetType;
            }

            public Image<Rgba32> Image { get; }
            public XboxAssetType AssetType { get; }
        }

        public class XboxAssetInfo
        {
            private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };
            private readonly XboxTitleInfo _titleInfo;
            private XboxAsset? _asset;

            public XboxAssetInfo(Uri assetUrl, XboxAssetType assetType, XboxTitleInfo titleInfo)
            {
                AssetUrl = assetUrl;
                AssetType = assetType;
                _titleInfo = titleInfo;
            }

            public XboxAssetType AssetType { get; }
            public Uri AssetUrl { get; }
            public bool HaveAsset => _asset != null;

            public XboxAsset GetAsset()
            {
                if (_asset != null)
                    return _asset;

                var data = Http.GetByteArrayAsync(AssetUrl).GetAwaiter().GetResult();
                using var stream = new MemoryStream(data);
                var image = Image.Load<Rgba32>(stream);
                return _asset = new XboxAsset(image, AssetType);
            }

            public override string ToString()
            {
                return $"{_titleInfo.Title} [ {_titleInfo.TitleId} ] {AssetType}";
            }
        }

        public enum XboxAssetType
        {
            Icon,
            Banner,
            Background,
            Screenshot
        }
    }
}
