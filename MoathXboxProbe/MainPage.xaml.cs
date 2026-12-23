using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;
using Windows.ApplicationModel;
using Windows.Foundation.Metadata;
using Windows.Gaming.Input;
using Windows.Gaming.XboxLive.Storage;
using Windows.Networking;
using Windows.Networking.Connectivity;
using Windows.Security.ExchangeActiveSyncProvisioning;
using Windows.Storage;
using Windows.System;
using Windows.System.Profile;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace MoathXboxProbe
{
    public sealed partial class MainPage : Page
    {
        public MainPage()
        {
            InitializeComponent();
            Loaded += async (s, e) => await RunProbeAsync();
        }

        private async void RunButton_Click(object sender, RoutedEventArgs e)
        {
            await RunProbeAsync();
        }

        private static async Task<string> TryAsync(string label, Func<Task<string>> body)
        {
            try
            {
                return label + ": " + await body();
            }
            catch (Exception ex)
            {
                return label + ": FAILED [" + ex.GetType().Name + " 0x" +
                       ex.HResult.ToString("X8") + "] " + ex.Message;
            }
        }

        private static string Try(string label, Func<string> body)
        {
            try
            {
                return label + ": " + body();
            }
            catch (Exception ex)
            {
                return label + ": FAILED [" + ex.GetType().Name + " 0x" +
                       ex.HResult.ToString("X8") + "] " + ex.Message;
            }
        }

        private async Task RunProbeAsync()
        {
            RunButton.IsEnabled = false;
            StatusText.Text = "جارٍ الفحص...";
            var sb = new StringBuilder();
            sb.AppendLine("Moath Xbox Probe report — " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));
            sb.AppendLine();

            // ---- Device / OS ----
            sb.AppendLine("== Device / OS ==");
            sb.AppendLine(Try("DeviceFamily", () => AnalyticsInfo.VersionInfo.DeviceFamily));
            sb.AppendLine(Try("DeviceFamilyVersion", () =>
            {
                ulong v = ulong.Parse(AnalyticsInfo.VersionInfo.DeviceFamilyVersion);
                return ((v >> 48) & 0xFFFF) + "." + ((v >> 32) & 0xFFFF) + "." +
                       ((v >> 16) & 0xFFFF) + "." + (v & 0xFFFF);
            }));
            sb.AppendLine(Try("Manufacturer", () => new EasClientDeviceInformation().SystemManufacturer));
            sb.AppendLine(Try("ProductName", () => new EasClientDeviceInformation().SystemProductName));
            sb.AppendLine(Try("FriendlyName", () => new EasClientDeviceInformation().FriendlyName));
            sb.AppendLine(Try("OperatingSystem", () => new EasClientDeviceInformation().OperatingSystem));
            sb.AppendLine(Try("Package", () =>
                Package.Current.Id.Name + " " + Package.Current.Id.Version.Major + "." +
                Package.Current.Id.Version.Minor + " arch=" + Package.Current.Id.Architecture));
            sb.AppendLine();

            // ---- Signed-in user ----
            sb.AppendLine("== User ==");
            User currentUser = null;
            sb.AppendLine(await TryAsync("Users", async () =>
            {
                IReadOnlyList<User> users = await User.FindAllAsync();
                if (users.Count > 0) currentUser = users[0];
                return users.Count + " user(s) visible to this app";
            }));
            if (currentUser != null)
            {
                sb.AppendLine(await TryAsync("DisplayName", async () =>
                    (await currentUser.GetPropertyAsync(KnownUserProperties.DisplayName))?.ToString() ?? "(null)"));
                sb.AppendLine(await TryAsync("AccountName", async () =>
                    (await currentUser.GetPropertyAsync(KnownUserProperties.AccountName))?.ToString() ?? "(null)"));
                sb.AppendLine(Try("AuthenticationStatus", () => currentUser.AuthenticationStatus.ToString()));
                sb.AppendLine(Try("Type", () => currentUser.Type.ToString()));
            }
            sb.AppendLine();

            // ---- Xbox Live / Connected Storage ----
            sb.AppendLine("== Xbox Live / Connected Storage ==");
            sb.AppendLine(Try("GameSaveProvider type present", () =>
                ApiInformation.IsTypePresent("Windows.Gaming.XboxLive.Storage.GameSaveProvider").ToString()));
            sb.AppendLine(Try("GameSaveContainer type present", () =>
                ApiInformation.IsTypePresent("Windows.Gaming.XboxLive.Storage.GameSaveContainer").ToString()));
            if (currentUser != null)
            {
                // Dummy SCID on purpose: this app has no Xbox Live title association.
                // The exact status/exception is the evidence we want to document.
                sb.AppendLine(await TryAsync("GameSaveProvider.GetForUserAsync(dummy SCID)", async () =>
                {
                    GameSaveProviderGetResult result = await GameSaveProvider.GetForUserAsync(
                        currentUser, "00000000-0000-0000-0000-000000000000");
                    return "Status=" + result.Status +
                           (result.Value != null ? ", provider obtained" : ", no provider");
                }));
            }
            else
            {
                sb.AppendLine("GameSaveProvider.GetForUserAsync: SKIPPED (no user visible)");
            }
            sb.AppendLine();

            // ---- Retail files / sandbox ----
            sb.AppendLine("== Files / sandbox ==");
            sb.AppendLine(Try("InstalledLocation", () => Package.Current.InstalledLocation.Path));
            sb.AppendLine(Try("LocalFolder", () => ApplicationData.Current.LocalFolder.Path));
            foreach (string path in new[] { @"C:\", @"D:\", @"E:\", @"Q:\", @"S:\" })
            {
                string p = path;
                sb.AppendLine(await TryAsync("Open " + p, async () =>
                {
                    StorageFolder folder = await StorageFolder.GetFolderFromPathAsync(p);
                    var items = await folder.GetItemsAsync();
                    return "opened, " + items.Count + " item(s) at root";
                }));
            }
            sb.AppendLine(await TryAsync("DocumentsLibrary", async () =>
            {
                var items = await KnownFolders.DocumentsLibrary.GetItemsAsync();
                return items.Count + " item(s)";
            }));
            sb.AppendLine();

            // ---- Network ----
            sb.AppendLine("== Network ==");
            sb.AppendLine(Try("InternetProfile", () =>
            {
                ConnectionProfile profile = NetworkInformation.GetInternetConnectionProfile();
                return profile == null ? "(none)" :
                    profile.ProfileName + ", connectivity=" + profile.GetNetworkConnectivityLevel();
            }));
            sb.AppendLine(Try("HostNames", () =>
            {
                var names = new List<string>();
                foreach (HostName host in NetworkInformation.GetHostNames())
                {
                    if (host.Type == HostNameType.Ipv4 || host.Type == HostNameType.Ipv6)
                        names.Add(host.CanonicalName);
                }
                return names.Count == 0 ? "(none)" : string.Join(", ", names);
            }));
            sb.AppendLine();

            // ---- Input / API surface ----
            sb.AppendLine("== Input / API surface ==");
            sb.AppendLine(Try("Gamepads connected", () => Gamepad.Gamepads.Count.ToString()));
            foreach (string type in new[]
            {
                "Windows.Gaming.Input.Gamepad",
                "Windows.Gaming.UI.GameBar",
                "Windows.Xbox.System.Internal.Console",
                "Windows.System.Launcher",
                "Windows.Storage.KnownFolders",
                "Windows.Devices.Enumeration.DeviceInformation"
            })
            {
                string t = type;
                sb.AppendLine(Try("TypePresent " + t, () => ApiInformation.IsTypePresent(t).ToString()));
            }
            sb.AppendLine();
            sb.AppendLine("Declared capabilities: internetClient, privateNetworkClientServer, userAccountInformation");
            sb.AppendLine("Note: retail game saves live in the Retail partition; Dev Mode apps run in an");
            sb.AppendLine("isolated Dev partition. This report documents what this app could actually reach.");

            string report = sb.ToString();
            ReportText.Text = report;

            try
            {
                StorageFile file = await ApplicationData.Current.LocalFolder.CreateFileAsync(
                    "probe-report.txt", CreationCollisionOption.ReplaceExisting);
                await FileIO.WriteTextAsync(file, report);
                StatusText.Text = "اكتمل الفحص — حُفظ التقرير في LocalFolder/probe-report.txt";
            }
            catch (Exception ex)
            {
                StatusText.Text = "اكتمل الفحص — تعذّر حفظ التقرير: " + ex.Message;
            }

            RunButton.IsEnabled = true;
            RunButton.Focus(FocusState.Programmatic);
        }
    }
}
