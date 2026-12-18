using D4Companion.Helpers;
using D4Companion.Interfaces;
using D4Companion.Services;
using D4Companion.ViewModels;
using D4Companion.Views;
using D4Companion.WebBridge;
using MahApps.Metro.Controls.Dialogs;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Web.WebView2.Core;
using NLog;
using NLog.Extensions.Logging;
using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace D4Companion
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        private static Mutex? _mutex = null;
        private static Logger _logger = LogManager.GetCurrentClassLogger();

        // Start of Constructors region

        #region Constructors

        static App()
        {
            ToolTipService.InitialShowDelayProperty.OverrideMetadata(typeof(FrameworkElement), new FrameworkPropertyMetadata(100));
            EventManager.RegisterClassHandler(
                typeof(Window),
                FrameworkElement.LoadedEvent,
                new RoutedEventHandler((sender, _) =>
                {
                    if (sender is Window w && w.ShowInTaskbar)
                    {
                        WindowIconHelper.ApplyNativeIcons(w);
                    }
                }));
        }

        public App()
        {
            if (Directory.Exists(AppContext.BaseDirectory))
            {
                Directory.SetCurrentDirectory(AppContext.BaseDirectory);
            }

            InitializeComponent();

            Services = ConfigureServices();
        }

        #endregion

        // Start of Properties region

        #region Properties

        /// <summary>
        /// Gets the current <see cref="App"/> instance in use
        /// </summary>
        public new static App Current => (App)Application.Current;

        /// <summary>
        /// Gets the <see cref="IServiceProvider"/> instance to resolve application services.
        /// </summary>
        public IServiceProvider Services { get; }

        public AppStartupOptions StartupOptions { get; private set; } = new(false, "/", null);

        #endregion

        // Start of Event handlers region

        #region Event handlers

        protected override void OnStartup(StartupEventArgs e)
        {
            WindowIconHelper.SetProcessAppUserModelId();

            const string appName = "D4Companion";

            bool createdNew;

            _mutex = new Mutex(true, appName, out createdNew);

            if (!createdNew)
            {
                Application.Current.Shutdown();
                return;
            }

            StartupOptions = AppStartupOptions.Parse(e.Args);
            base.OnStartup(e);

            SetupExceptionHandling();

            bool useWebUi = StartupOptions.UseWebUi;
            if (useWebUi && !IsWebView2Available())
            {
                _logger.Warn("WebView2 Runtime is unavailable; falling back to legacy WPF MainWindow.");
                useWebUi = false;
            }

            _logger.Info("Starting D4Companion (UseWebUi={0}, StartRoute={1})", useWebUi, StartupOptions.StartRoute);

            // Parse static catalogs while WebView2 starts. Readers share the initialization lock.
            if (useWebUi)
                _ = Task.Run(D2CoreCatalogCache.EnsureInitialized);

            Window mainWindow = useWebUi
                ? new WebShellWindow(Services, StartupOptions)
                : new MainWindow();

            MainWindow = mainWindow;
            mainWindow.Show();
        }

        private static bool IsWebView2Available()
        {
            try
            {
                return !string.IsNullOrWhiteSpace(CoreWebView2Environment.GetAvailableBrowserVersionString());
            }
            catch
            {
                return false;
            }
        }

        protected override void OnExit(ExitEventArgs e)
        {
            try
            {
                (Services as IDisposable)?.Dispose();
            }
            catch
            {
                // Best-effort cleanup on shutdown
            }
            base.OnExit(e);
        }

        #endregion

        // Start of Methods region

        #region Methods

        private static IServiceProvider ConfigureServices()
        {
            var services = new ServiceCollection();

            // Logging
            services.AddLogging(loggingBuilder => loggingBuilder.AddNLog(configFileRelativePath: "Config/NLog.config"));

            // Services
            services.AddSingleton<IAffixManager, AffixManager>();
            services.AddSingleton<IBuildsManagerD2Core, BuildsManagerD2Core>();
            services.AddSingleton<IBuildsManagerD4Builds, BuildsManagerD4Builds>();
            services.AddSingleton<IBuildsManagerInfinityBuilds, BuildsManagerInfinityBuilds>();
            services.AddSingleton<IBuildsManagerMaxroll, BuildsManagerMaxroll>();
            services.AddSingleton<IBuildsManagerMobalytics, BuildsManagerMobalytics>();
            services.AddSingleton<IDashboardManager, DashboardManager>();
            services.AddSingleton<IDialogCoordinator, DialogCoordinator>();
            services.AddSingleton<IHttpClientHandler, HttpClientHandler>();
            services.AddSingleton<IOcrHandler, OcrHandler>();
            services.AddSingleton<IOverlayHandler, OverlayHandler>();
            services.AddSingleton<IReleaseManager, ReleaseManager>();
            services.AddSingleton<ISettingsManager, SettingsManager>();
            services.AddSingleton<IScreenCaptureHandler, ScreenCaptureHandler>();
            services.AddSingleton<IScreenProcessHandler, ScreenProcessHandler>();
            services.AddSingleton<ISystemPresetManager, SystemPresetManager>();
            services.AddSingleton<ITradeItemManager, TradeItemManager>();
            services.AddSingleton<CharacterSnapshotService>();
            services.AddSingleton<RemoteDataSyncService>();
            services.AddSingleton<PerformanceMonitorService>();
            services.AddSingleton<OcrFeedbackRecorder>();
            services.AddSingleton<FarmingTelemetryService>();
            services.AddSingleton<SeasonGuideService>();
            services.AddSingleton<CrossClassValueRadar>();
            services.AddSingleton<ItemComparisonService>();
            services.AddSingleton<BossPartyTrackerService>();
            services.AddSingleton<CustomFontPresetBuilder>();
            services.AddSingleton<ParagonGuideService>();
            services.AddSingleton<PitPaceTrackerService>();
            services.AddSingleton<RunewordCraftAnalyzer>();
            services.AddSingleton<AppRuntimeHost>();
            services.AddSingleton<WebRpcDispatcher>();

            // ViewModels
            services.AddTransient<AffixViewModel>();
            services.AddTransient<DashboardViewModel>();
            services.AddTransient<DebugViewModel>();
            services.AddTransient<LoggingViewModel>();
            services.AddTransient<MainWindowViewModel>();
            services.AddTransient<SettingsViewModel>();
            services.AddTransient<ThumbnailWindowViewModel>();
            services.AddTransient<TradeViewModel>();

            return services.BuildServiceProvider();
        }

        private void SetupExceptionHandling()
        {
            AppDomain.CurrentDomain.UnhandledException += (s, e) =>
                LogUnhandledException((Exception)e.ExceptionObject, "AppDomain.CurrentDomain.UnhandledException");

            DispatcherUnhandledException += (s, e) =>
            {
                LogUnhandledException(e.Exception, "Application.Current.DispatcherUnhandledException");
                e.Handled = true;
            };

            TaskScheduler.UnobservedTaskException += (s, e) =>
            {
                LogUnhandledException(e.Exception, "TaskScheduler.UnobservedTaskException");
                e.SetObserved();
            };
        }

        private void LogUnhandledException(Exception exception, string source)
        {
            string message = $"Unhandled exception ({source})";
            try
            {
                System.Reflection.AssemblyName assemblyName = System.Reflection.Assembly.GetExecutingAssembly().GetName();
                message = string.Format("Unhandled exception in {0} v{1}", assemblyName.Name, assemblyName.Version);
            }
            catch (Exception ex)
            {
                _logger.Error(ex, "Exception in LogUnhandledException");
            }
            finally
            {
                _logger.Error(exception, message);
            }
        }

        #endregion
    }
}
