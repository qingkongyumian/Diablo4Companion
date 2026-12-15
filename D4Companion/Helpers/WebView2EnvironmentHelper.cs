using Microsoft.Web.WebView2.Core;
using System;
using System.IO;
using System.Threading.Tasks;

namespace D4Companion.Helpers
{
    /// <summary>
    /// Provides a single shared WebView2 environment across views so user data folder locks never collide.
    /// </summary>
    public static class WebView2EnvironmentHelper
    {
        private static readonly object Sync = new();
        private static Task<CoreWebView2Environment>? _environmentTask;

        public static Task<CoreWebView2Environment> GetSharedEnvironmentAsync()
        {
            lock (Sync)
            {
                if (_environmentTask == null || _environmentTask.IsFaulted || _environmentTask.IsCanceled)
                {
                    _environmentTask = CreateSharedEnvironmentAsync();
                }

                return _environmentTask;
            }
        }

        private static async Task<CoreWebView2Environment> CreateSharedEnvironmentAsync()
        {
            try
            {
                string userDataDir = Path.Combine(AppContext.BaseDirectory, "Config", "WebView2Cache");
                Directory.CreateDirectory(userDataDir);
                return await CoreWebView2Environment.CreateAsync(null, userDataDir).ConfigureAwait(true);
            }
            catch
            {
                lock (Sync)
                {
                    _environmentTask = null;
                }
                throw;
            }
        }
    }
}
