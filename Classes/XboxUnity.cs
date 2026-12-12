using SixLabors.ImageSharp;
using SixLabors.ImageSharp.PixelFormats;
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Runtime.Serialization;
using System.Runtime.Serialization.Json;
using System.Threading.Tasks;
using AuroraAssetEditorLinux.Classes;
using AuroraAssetEditorLinux.Controls;
using AuroraAssetEditorLinux.Dialogs;
using AuroraAssetEditorLinux.Helpers;
using AuroraAssetEditorLinux.Models;
using FluentFTP;

namespace AuroraAssetEditorLinux.Classes
{
    internal static class XboxUnity
    {
        private static readonly DataContractJsonSerializer Serializer = new DataContractJsonSerializer(typeof(UnityResponse[]));

        private static readonly HttpClient Http = CreateHttpClient();

        private static HttpClient CreateHttpClient()
        {
            var handler = new SocketsHttpHandler
            {
                // Prefer IPv4: on hosts without an IPv6 route the dual-stack
                // name resolves to an unreachable AAAA address first and the
                // whole request times out instead of falling back.
                ConnectCallback = async (context, cancellationToken) =>
                {
                    var addresses = await Dns.GetHostAddressesAsync(context.DnsEndPoint.Host, cancellationToken)
                        .ConfigureAwait(false);
                    Exception? lastError = null;

                    foreach (var address in addresses.OrderBy(a => a.AddressFamily == AddressFamily.InterNetwork ? 0 : 1))
                    {
                        var socket = new Socket(address.AddressFamily, SocketType.Stream, ProtocolType.Tcp);
                        try
                        {
                            await socket.ConnectAsync(new IPEndPoint(address, context.DnsEndPoint.Port), cancellationToken)
                                .ConfigureAwait(false);
                            return new NetworkStream(socket, true);
                        }
                        catch (Exception ex)
                        {
                            lastError = ex;
                            socket.Dispose();
                        }
                    }

                    throw new IOException($"Unable to connect to {context.DnsEndPoint}", lastError);
                }
            };

            var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(60) };
            client.DefaultRequestHeaders.UserAgent.ParseAdd("AuroraAssetEditorLinux/1.1");
            return client;
        }

        private static string GetUnityUrl(string searchTerm)
        {
            return $"http://xboxunity.net/api/Covers/{WebUtility.UrlEncode(searchTerm)}";
        }

        public static XboxUnityAsset[] GetUnityCoverInfo(string searchTerm)
        {
            try
            {
                var data = Http.GetByteArrayAsync(GetUnityUrl(searchTerm)).GetAwaiter().GetResult();
                if (data.Length == 0)
                    return Array.Empty<XboxUnityAsset>();

                using var stream = new MemoryStream(data);
                var responses = (UnityResponse[]?)Serializer.ReadObject(stream);
                if (responses == null)
                    return Array.Empty<XboxUnityAsset>();

                return responses.Select(t => new XboxUnityAsset(t)).ToArray();
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError(ex, $"XboxUnity.GetUnityCoverInfo({searchTerm})");
                return Array.Empty<XboxUnityAsset>();
            }
        }

        public static async Task<string> GetHomebrewTitleFromFtp(string path)
        {
            try
            {
            var data = await App.FtpOperations.GetAssetData("GameCoverInfo.bin", path);
                if (data == null || data.Length < 10)
                    return "N/A";

                using var ms = new MemoryStream(data);
                var response = (UnityResponse[]?)Serializer.ReadObject(ms);
                if (response == null || response.Length == 0)
                    return "N/A";

                return response[0].Name ?? "N/A";
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError(ex, $"XboxUnity.GetHomebrewTitleFromFtp({path})");
                return "N/A";
            }
        }

        [DataContract]
        internal class UnityResponse
        {
            [DataMember(Name = "titleid")]
            public string? TitleId { get; set; }

            [DataMember(Name = "name")]
            public string? Name { get; set; }

            [DataMember(Name = "official")]
            public bool Official { get; set; }

            [DataMember(Name = "filesize")]
            public string? FileSize { get; set; }

            [DataMember(Name = "url")]
            public string? Url { get; set; }

            [DataMember(Name = "front")]
            public string? Front { get; set; }

            [DataMember(Name = "thumbnail")]
            public string? Thumbnail { get; set; }

            [DataMember(Name = "author")]
            public string? Author { get; set; }

            [DataMember(Name = "uploaddate")]
            public string? UploadDate { get; set; }

            [DataMember(Name = "rating")]
            public string? Rating { get; set; }

            [DataMember(Name = "link")]
            public string? Link { get; set; }
        }

        public class XboxUnityAsset
        {
            private readonly UnityResponse _unityResponse;
            private Image<Rgba32>? _cover;

            public XboxUnityAsset(UnityResponse response)
            {
                _unityResponse = response;
            }

            public bool HaveAsset => _cover != null;

            public string? Title => _unityResponse.Name;

            private static Image<Rgba32>? GetImage(string? url)
            {
                if (string.IsNullOrEmpty(url))
                    return null;

                try
                {
                    var data = Http.GetByteArrayAsync(url).GetAwaiter().GetResult();
                    using var ms = new MemoryStream(data);
                    return Image.Load<Rgba32>(ms);
                }
                catch (Exception ex)
                {
                    ErrorLogger.LogError(ex, $"XboxUnityAsset.GetImage({url})");
                    return null;
                }
            }

            public Image<Rgba32>? GetCover()
            {
                if (_cover != null)
                    return _cover;

                _cover = GetImage(_unityResponse.Url);
                return _cover;
            }

            public override string ToString()
            {
                var name = _unityResponse.Name ?? Localization.T("Unknown");
                var rating = _unityResponse.Rating ?? Localization.T("N/A");
                return _unityResponse.Official
                    ? Localization.F("Official cover for {0} Rating: {1}", name, rating)
                    : Localization.F("Cover for {0} Rating: {1}", name, rating);
            }
        }
    }
}
