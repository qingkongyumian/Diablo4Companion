using System;

namespace D4Companion.WebBridge
{
    public sealed record AppStartupOptions(
        bool UseWebUi,
        string StartRoute,
        string? DevServerUrl)
    {
        public static AppStartupOptions Parse(string[] args, Func<string, string?>? getEnv = null)
        {
            getEnv ??= Environment.GetEnvironmentVariable;

            bool? cliUseWebUi = null;
            string? cliRoute = null;

            for (int i = 0; i < args.Length; i++)
            {
                string arg = args[i] ?? string.Empty;
                if (arg.Equals("--legacy-wpf", StringComparison.OrdinalIgnoreCase))
                {
                    cliUseWebUi = false;
                }
                else if (arg.Equals("--web-ui", StringComparison.OrdinalIgnoreCase))
                {
                    cliUseWebUi = true;
                }
                else if (arg.Equals("--gallery", StringComparison.OrdinalIgnoreCase))
                {
                    cliRoute = "/__gallery";
                }
                else if (arg.Equals("--route", StringComparison.OrdinalIgnoreCase) && i + 1 < args.Length)
                {
                    cliRoute = args[++i];
                }
                else if (arg.StartsWith("--route=", StringComparison.OrdinalIgnoreCase))
                {
                    cliRoute = arg["--route=".Length..];
                }
            }

            string? envWebUi = getEnv("D4C_WEB_UI");
            bool envEnabled = string.Equals(envWebUi, "1", StringComparison.OrdinalIgnoreCase)
                || string.Equals(envWebUi, "true", StringComparison.OrdinalIgnoreCase);

            bool useWebUi = cliUseWebUi ?? envEnabled;

            string rawRoute = cliRoute
                ?? getEnv("D4C_WEB_START_ROUTE")
                ?? "/";
            string normalizedRoute = NormalizeRoute(rawRoute);

            string? devUrl = getEnv("D4C_WEB_DEV_URL");
            devUrl = string.IsNullOrWhiteSpace(devUrl) ? null : devUrl.Trim().TrimEnd('/');

            return new AppStartupOptions(useWebUi, normalizedRoute, devUrl);
        }

        private static string NormalizeRoute(string? route)
        {
            if (string.IsNullOrWhiteSpace(route))
                return "/";

            string trimmed = route.Trim();
            return trimmed.StartsWith('/') ? trimmed : $"/{trimmed}";
        }
    }
}
