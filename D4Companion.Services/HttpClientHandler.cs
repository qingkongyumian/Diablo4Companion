using CommunityToolkit.Mvvm.Messaging;
using D4Companion.Interfaces;
using D4Companion.Messages;
using Microsoft.Extensions.Logging;
using System.IO;
using System.Net.Http;
using System.Net.Http.Handlers;
using System.Net.Http.Headers;

namespace D4Companion.Services
{
    public class HttpClientHandler : IHttpClientHandler
    {
        private readonly ILogger _logger;

        // HttpClient is intended to be instantiated once per application, rather than per-use.
        private HttpClient? _client;

        // Start of Constructor region

        #region Constructor

        public HttpClientHandler(ILogger<HttpClientHandler> logger)
        {
            // Init services
            _logger = logger;

            // Init client
            InitClient();
        }

        #endregion

        // Start of Properties region

        #region Properties

        #endregion

        // Start of Events region

        #region Events

        #endregion

        // Start of Methods region

        #region Methods

        private void InitClient()
        {
            var progressMessageHandler = new ProgressMessageHandler(new System.Net.Http.HttpClientHandler());
            progressMessageHandler.HttpSendProgress += (sender, e) =>
            {
                WeakReferenceMessenger.Default.Send(new UploadProgressUpdatedMessage(new HttpProgress
                {
                    Bytes = e.BytesTransferred,
                    Progress = e.ProgressPercentage
                }));
            };

            progressMessageHandler.HttpReceiveProgress += (sender, e) =>
            {
                WeakReferenceMessenger.Default.Send(new DownloadProgressUpdatedMessage(new HttpProgress
                {
                    Bytes = e.BytesTransferred,
                    Progress = e.ProgressPercentage
                }));
            };
            _client = new HttpClient(progressMessageHandler)
            {
                Timeout = TimeSpan.FromSeconds(25)
            };

            // Config client
            _client.DefaultRequestHeaders.CacheControl = new CacheControlHeaderValue
            {
                NoCache = true
            };
            _client.DefaultRequestHeaders.Add("User-Agent", "D4Companion");
        }

        public Task<string> GetRequest(string uri) => GetRequest(uri, CancellationToken.None);

        public async Task<string> GetRequest(string uri, CancellationToken cancellationToken)
        {
            if (_client == null) return string.Empty;

            const int maxAttempts = 2;
            string responseAsString = string.Empty;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                HttpResponseMessage? response = null;
                responseAsString = string.Empty;
                try
                {
                    using var linkedCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                    linkedCts.CancelAfter(TimeSpan.FromSeconds(25));

                    response = await _client.GetAsync(uri, linkedCts.Token);
                    responseAsString = await response.Content.ReadAsStringAsync(linkedCts.Token);
                    response.EnsureSuccessStatusCode();
                    return responseAsString;
                }
                catch (OperationCanceledException ex) when (!cancellationToken.IsCancellationRequested && attempt < maxAttempts)
                {
                    _logger.LogWarning(ex, $"GetRequest({uri}) timed out on attempt {attempt}, retrying...");
                    await Task.Delay(600, cancellationToken);
                }
                catch (HttpRequestException ex) when (response == null && attempt < maxAttempts)
                {
                    _logger.LogWarning(ex, $"GetRequest({uri}) network error on attempt {attempt}, retrying...");
                    await Task.Delay(600, cancellationToken);
                }
                catch (Exception ex)
                {
                    if (response != null)
                    {
                        _logger.LogError(ex, $"GetRequest({uri}). Response: {responseAsString}");
                    }
                    else
                    {
                        _logger.LogError(ex, $"GetRequest({uri}).");
                    }

                    return responseAsString;
                }
            }

            return responseAsString;
        }

        public async Task DownloadZip(string uri)
        {
            Stream? stream = null;

            try
            {
                var fileName = Path.GetFileName(uri);
                if (string.IsNullOrWhiteSpace(fileName)) return;
                if (_client == null) return;

                stream = await _client.GetStreamAsync(uri);
                using (var fileStream = File.Create(fileName))
                {
                    stream.CopyTo(fileStream);
                }

                WeakReferenceMessenger.Default.Send(new DownloadCompletedMessage(fileName));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"GetRequest({uri}).");
            }
        }

        public async Task DownloadZipSystemPreset(string uri)
        {
            Stream? stream = null;

            try
            {
                var fileName = Path.GetFileName(uri);
                if (string.IsNullOrWhiteSpace(fileName)) return;
                if (_client == null) return;

                stream = await _client.GetStreamAsync(uri);
                using (var fileStream = File.Create($".\\Images\\{fileName}"))
                {
                    stream.CopyTo(fileStream);
                }

                WeakReferenceMessenger.Default.Send(new DownloadSystemPresetCompletedMessage(fileName));
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, $"GetRequest({uri}).");
            }
        }

        #endregion
    }
}