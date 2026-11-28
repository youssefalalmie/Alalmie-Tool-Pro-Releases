using System.IO;
using System.Text.RegularExpressions;
using System.Windows;

namespace Alalmie.Tool;

public partial class MainWindow
{
    // Authorized ADB reads only. Android property reads cannot rewrite a hardware-backed Samsung serial.
    private async void SamsungCopySn_Click(object sender, RoutedEventArgs e)
    {
        await RunNormalModeOperationAsync("Samsung Copy SN (read-only)", async (device, token) =>
        {
            using var limit = CancellationTokenSource.CreateLinkedTokenSource(token);
            limit.CancelAfter(TimeSpan.FromSeconds(35));

            async Task<string> Property(string key)
            {
                limit.Token.ThrowIfCancellationRequested();
                var value = await RunNormalAdbAsync(
                    new[] { "-s", device.Serial, "shell", "getprop", key }, limit.Token);
                return value.Trim().Replace("\r", "").Replace("\n", "");
            }

            var brand = await Property("ro.product.brand");
            var manufacturer = await Property("ro.product.manufacturer");
            if (!brand.Equals("samsung", StringComparison.OrdinalIgnoreCase) &&
                !manufacturer.Equals("samsung", StringComparison.OrdinalIgnoreCase))
            {
                Log.AppendText("[Samsung] FAILED: The connected device is not verified as Samsung.\n");
                Log.AppendText("[Samsung] No serial number was copied.\n");
                return false;
            }

            string model = await Property("ro.product.model");
            string serial = await Property("ro.serialno");
            string bootSerial = await Property("ro.boot.serialno");

            static bool Valid(string value) =>
                value.Length is >= 4 and <= 80 &&
                !value.Equals("unknown", StringComparison.OrdinalIgnoreCase) &&
                !value.Equals("null", StringComparison.OrdinalIgnoreCase) &&
                Regex.IsMatch(value, @"\A[A-Za-z0-9._-]+\z");

            bool primaryValid = Valid(serial);
            bool bootValid = Valid(bootSerial);
            Log.AppendText("[Samsung] Manufacturer: " + manufacturer + "\n");
            Log.AppendText("[Samsung] Model: " + model + "\n");
            Log.AppendText("[Samsung] ADB transport ID: " + device.Serial + " (not proof of hardware SN)\n");
            Log.AppendText("[Samsung] ro.serialno: " + (primaryValid ? serial : "Not reported") + "\n");
            Log.AppendText("[Samsung] ro.boot.serialno: " + (bootValid ? bootSerial : "Not reported") + "\n");

            if (primaryValid && bootValid &&
                !serial.Equals(bootSerial, StringComparison.OrdinalIgnoreCase))
            {
                Log.AppendText("[Samsung] WARNING: The two reported serial numbers differ.\n");
                MessageBox.Show(this,
                    "Samsung reports different values for ro.serialno and ro.boot.serialno.\n" +
                    "No value was copied automatically. Verify the genuine SN on the device and service records.\n\n" +
                    "القيمتان مختلفتان؛ لم يتم نسخ أي رقم تلقائياً.",
                    "Samsung Copy SN — verify first", MessageBoxButton.OK, MessageBoxImage.Warning);
                return false;
            }

            string chosen = primaryValid ? serial : bootValid ? bootSerial : "";
            if (chosen.Length == 0)
            {
                Log.AppendText("[Samsung] FAILED: No usable serial number reported via standard ADB.\n");
                MessageBox.Show(this,
                    "This Samsung did not expose a valid serial through standard ADB properties.\n" +
                    "ADB cannot change or restore a hardware serial number with getprop/setprop.",
                    "Samsung Copy SN", MessageBoxButton.OK, MessageBoxImage.Information);
                return false;
            }

            token.ThrowIfCancellationRequested();
            try { Clipboard.SetText(chosen); }
            catch (System.Runtime.InteropServices.ExternalException ex)
            {
                Log.AppendText("[Samsung] FAILED: Clipboard is unavailable: " + ex.Message + "\n");
                return false;
            }

            Log.AppendText("[Samsung] SUCCESS: Reported SN copied to Windows clipboard.\n");
            Log.AppendText("[Samsung] Read-only operation: no serial modification, IMEI edit or device write.\n");
            MessageBox.Show(this,
                "Reported serial number copied:\n" + chosen +
                "\n\nThis is a read-only ADB operation. No device identifier was changed.",
                "Samsung Copy SN", MessageBoxButton.OK, MessageBoxImage.Information);
            return true;
        });
    }
}
