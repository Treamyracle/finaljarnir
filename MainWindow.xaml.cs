// MainWindow.xaml.cs
using Microsoft.UI.Xaml;
using System;
using System.Diagnostics;     // Untuk Stopwatch
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Windows.Networking.Connectivity; // Untuk NetworkInformation
using Windows.Storage;                 // Untuk StorageFile, StorageFolder
using Windows.Storage.Pickers;         // Untuk FileOpenPicker, FileSavePicker
using WinRT.Interop;                 // Untuk WindowNative.GetWindowHandle

namespace BleWifiDirectSample
{
    public sealed partial class MainWindow : Window
    {
        // Gunakan port yang tidak umum
        private const int AppPort = 9001;
        private TcpListener _listener;

        public MainWindow()
        {
            this.InitializeComponent();
            // Tampilkan IP saat startup, tapi server belum jalan
            DisplayMyIpAddress(false);
        }

        // --- LOGIKA SERVER ---

        /// <summary>
        /// Dipanggil saat tombol "Mulai Server" diklik
        /// </summary>
        private void BtnStartServer_Click(object sender, RoutedEventArgs e)
        {
            // Perbarui UI untuk menampilkan IP dan status "ON"
            DisplayMyIpAddress(true);

            // Mulai listener di background
            StartListeningForFiles();

            // Nonaktifkan tombol agar tidak diklik dua kali
            BtnStartServer.IsEnabled = false;
            BtnStartServer.Content = "Server Sedang Berjalan";
        }

        /// <summary>
        /// Memperbarui UI dengan IP dan status server
        /// </summary>
        private void DisplayMyIpAddress(bool isServerRunning)
        {
            var hosts = NetworkInformation.GetHostNames();
            // Filter IP: IPv4 dan BUKAN loopback (Loopback IANA ID = 24)
            var ip = hosts.FirstOrDefault(h =>
                h.Type == Windows.Networking.HostNameType.Ipv4 &&
                h.IPInformation.NetworkAdapter.IanaInterfaceType != 24);

            if (ip != null)
            {
                TxtMyIp.Text = $"My IP: {ip.CanonicalName} ({(isServerRunning ? "Server ON" : "Server OFF")})";
            }
            else
            {
                TxtMyIp.Text = "My IP: (Tidak ditemukan. Pastikan Anda terhubung ke Wi-Fi atau Ethernet)";
            }
        }

        /// <summary>
        /// Memulai Server (Listener) di background thread
        /// </summary>
        private void StartListeningForFiles()
        {
            Task.Run(async () =>
            {
                try
                {
                    _listener = new TcpListener(IPAddress.Any, AppPort);
                    _listener.Start();
                    LogStatus("Server dimulai. Menunggu file...");

                    while (true)
                    {
                        // Menunggu koneksi masuk
                        TcpClient client = await _listener.AcceptTcpClientAsync();
                        LogStatus("Klien terhubung. Menerima file...");

                        // Tangani file di thread terpisah agar listener tetap bisa menerima
                        _ = Task.Run(() => HandleIncomingFile(client));
                    }
                }
                catch (Exception ex)
                {
                    LogStatus($"Server Error: {ex.Message}");
                    // Jika gagal, aktifkan kembali tombol di UI thread
                    DispatcherQueue.TryEnqueue(() =>
                    {
                        BtnStartServer.IsEnabled = true;
                        BtnStartServer.Content = "Mulai Server (Gagal)";
                        DisplayMyIpAddress(false);
                    });
                }
            });
        }

        /// <summary>
        /// Logika untuk menangani file yang masuk (PERBAIKAN ANTI-KORUP)
        /// </summary>
        private async Task HandleIncomingFile(TcpClient client)
        {
            StorageFile tempFile = null;
            string receivedFileName;
            long receivedFileLen;

            try
            {
                using var stream = client.GetStream();

                // 1. Baca header nama file
                byte[] fileNameLenBytes = new byte[4];
                await stream.ReadAsync(fileNameLenBytes, 0, 4);
                int fileNameLen = BitConverter.ToInt32(fileNameLenBytes, 0);

                byte[] fileNameBytes = new byte[fileNameLen];
                await stream.ReadAsync(fileNameBytes, 0, fileNameLen);
                receivedFileName = Encoding.UTF8.GetString(fileNameBytes); // Simpan nama untuk nanti

                // 2. Baca header ukuran file
                byte[] fileLenBytes = new byte[8];
                await stream.ReadAsync(fileLenBytes, 0, 8);
                receivedFileLen = BitConverter.ToInt64(fileLenBytes, 0);

                LogStatus($"Menerima: {receivedFileName} ({receivedFileLen} bytes)");

                // 3. Simpan file ke folder temporer SEGERA
                StorageFolder tempFolder = ApplicationData.Current.TemporaryFolder;
                tempFile = await tempFolder.CreateFileAsync(
                    Guid.NewGuid().ToString() + ".tmp", // Nama file unik sementara
                    CreationCollisionOption.GenerateUniqueName);

                using (var tempStream = await tempFile.OpenStreamForWriteAsync())
                {
                    // Salin data dari jaringan langsung ke file temporer di disk
                    await stream.CopyToAsync(tempStream);
                }

                LogStatus($"File {receivedFileName} selesai diterima. Menunggu konfirmasi simpan...");
            }
            catch (Exception ex)
            {
                LogStatus($"Gagal menerima data: {ex.Message}");
                if (tempFile != null) await tempFile.DeleteAsync(); // Hapus file temp jika gagal
                client.Close();
                return; // Batalkan jika penerimaan gagal
            }
            finally
            {
                client.Close(); // Tutup koneksi setelah selesai menerima
            }

            // 4. File sudah aman di disk. SEKARANG baru tanya pengguna.
            DispatcherQueue.TryEnqueue(async () =>
            {
                var savePicker = new FileSavePicker
                {
                    SuggestedFileName = receivedFileName // Gunakan nama file asli
                };
                savePicker.FileTypeChoices.Add("All files", new[] { "." }.ToList());

                var hwnd = WindowNative.GetWindowHandle(this);
                InitializeWithWindow.Initialize(savePicker, hwnd);

                StorageFile saveFile = await savePicker.PickSaveFileAsync();

                if (saveFile != null)
                {
                    // Pindahkan file dari lokasi temp ke lokasi pilihan pengguna
                    await tempFile.MoveAndReplaceAsync(saveFile);
                    LogStatus($"File disimpan: {saveFile.Path}");
                }
                else
                {
                    // Pengguna membatalkan. Hapus file temporer.
                    LogStatus("Penyimpanan file dibatalkan. Menghapus file sementara.");
                    await tempFile.DeleteAsync();
                }
            });
        }


        // --- LOGIKA CLIENT (PENGIRIM) ---

        /// <summary>
        /// Dipanggil saat tombol "Kirim File" diklik
        /// </summary>
        // --- LOGIKA CLIENT (PENGIRIM) - UPDATE ---

        // --- LOGIKA CLIENT (PENGIRIM) - UPDATE FINAL ---

        private async void BtnSendFile_Click(object sender, RoutedEventArgs e)
        {
            string targetIp = TxtTargetIp.Text;
            if (string.IsNullOrWhiteSpace(targetIp))
            {
                LogStatus("Error: Masukkan IP tujuan.");
                return;
            }

            // --- BARU: Validasi Input Buffer Size ---
            if (!int.TryParse(TxtBufferSize.Text, out int bufferSizeKb) || bufferSizeKb <= 0)
            {
                LogStatus("Error: Buffer Size harus berupa angka positif (KB).");
                return;
            }
            // ---------------------------------------

            var openPicker = new FileOpenPicker();
            openPicker.FileTypeFilter.Add("*");
            var hwnd = WindowNative.GetWindowHandle(this);
            InitializeWithWindow.Initialize(openPicker, hwnd);

            StorageFile file = await openPicker.PickSingleFileAsync();
            if (file == null) return;

            // Kunci UI agar tidak diganti saat pengiriman berjalan
            BtnSendFile.IsEnabled = false;
            TxtTargetIp.IsEnabled = false;
            TxtBufferSize.IsEnabled = false;

            try
            {
                LogStatus($"Menghubungkan ke {targetIp}...");
                using var client = new TcpClient();
                await client.ConnectAsync(targetIp, AppPort);

                LogStatus("Terhubung. Mengirim file...");
                using var stream = client.GetStream();

                // 1. Kirim Header Nama File
                byte[] fileNameBytes = Encoding.UTF8.GetBytes(file.Name);
                await stream.WriteAsync(BitConverter.GetBytes(fileNameBytes.Length));
                await stream.WriteAsync(fileNameBytes);

                // 2. Kirim Header Ukuran File
                var props = await file.GetBasicPropertiesAsync();
                long totalFileSize = (long)props.Size;
                await stream.WriteAsync(BitConverter.GetBytes(totalFileSize));

                DispatcherQueue.TryEnqueue(() => TxtProgress.Text = "Mengirim... 0%");

                using (var fileStream = await file.OpenStreamForReadAsync())
                {
                    long totalBytesSent = 0;

                    // --- KONFIGURASI CHUNK / BUFFER (DINAMIS) ---
                    // Mengubah KB (dari input) menjadi Bytes
                    int bufferSizeInBytes = bufferSizeKb * 1024;

                    byte[] buffer = new byte[bufferSizeInBytes];

                    // String untuk UI
                    string chunkSizeDisplay = $"{bufferSizeKb} KB";
                    // ---------------------------------------------

                    int bytesRead;
                    var stopwatch = new Stopwatch();
                    stopwatch.Start();

                    // Variabel Tracking
                    long lastBytesSent = 0;
                    double lastTimestamp = 0;
                    long chunksSent = 0;

                    // Statistik
                    double maxSpeed = 0;
                    double minSpeed = double.MaxValue;

                    while ((bytesRead = await fileStream.ReadAsync(buffer, 0, buffer.Length)) > 0)
                    {
                        await stream.WriteAsync(buffer, 0, bytesRead);

                        totalBytesSent += bytesRead;
                        chunksSent++;

                        var currentTimestamp = stopwatch.Elapsed.TotalSeconds;
                        var timeDiff = currentTimestamp - lastTimestamp;

                        // Update UI setiap 0.5 detik
                        if (timeDiff >= 0.5)
                        {
                            // --- HITUNG SPEED ---
                            long bytesDiff = totalBytesSent - lastBytesSent;
                            double instantSpeed = (bytesDiff / (1024.0 * 1024.0)) / timeDiff;
                            double averageSpeed = (totalBytesSent / (1024.0 * 1024.0)) / currentTimestamp;

                            if (instantSpeed > maxSpeed) maxSpeed = instantSpeed;
                            if (instantSpeed < minSpeed && instantSpeed > 0) minSpeed = instantSpeed;
                            if (minSpeed == double.MaxValue) minSpeed = instantSpeed;

                            double percentage = (double)totalBytesSent / totalFileSize * 100.0;

                            // --- AMBIL SINYAL WI-FI ---
                            string wifiSignal = GetWifiSignalStrength();
                            // --------------------------

                            DispatcherQueue.TryEnqueue(() =>
                            {
                                TxtProgress.Text =
                                    $"Prog: {percentage:F1}% | Chunk: {chunkSizeDisplay} | WiFi: {wifiSignal}\n" +
                                    $"Cur: {instantSpeed:F1} MB/s | Avg: {averageSpeed:F1} MB/s\n" +
                                    $"Min: {minSpeed:F1} MB/s | Max: {maxSpeed:F1} MB/s\n" +
                                    $"Total Chunks: {chunksSent:N0}";
                            });

                            lastBytesSent = totalBytesSent;
                            lastTimestamp = currentTimestamp;
                        }
                    }
                    stopwatch.Stop();
                }

                DispatcherQueue.TryEnqueue(() => TxtProgress.Text = "Pengiriman Selesai.");
                LogStatus($"File '{file.Name}' berhasil dikirim dengan buffer {bufferSizeKb} KB.");
            }
            catch (Exception ex)
            {
                LogStatus($"Gagal mengirim: {ex.Message}");
                DispatcherQueue.TryEnqueue(() => TxtProgress.Text = "Pengiriman Gagal.");
            }
            finally
            {
                // Buka kembali kunci UI
                BtnSendFile.IsEnabled = true;
                TxtTargetIp.IsEnabled = true;
                TxtBufferSize.IsEnabled = true;
            }
        }

        /// <summary>
        /// Helper untuk update status dari thread manapun
        /// </summary>
        private void LogStatus(string message)
        {
            DispatcherQueue.TryEnqueue(() =>
            {
                // Menambahkan log baru di atas
                TxtStatus.Text = $"[{DateTime.Now:HH:mm:ss}] {message}\n" + TxtStatus.Text;
            });
        }


        /// <summary>
        /// Mendapatkan kekuatan sinyal Wi-Fi (0-5 Bars)
        /// </summary>
        private string GetWifiSignalStrength()
        {
            try
            {
                var profile = NetworkInformation.GetInternetConnectionProfile();
                if (profile != null && profile.IsWlanConnectionProfile)
                {
                    // Mengambil jumlah bar sinyal (0 sampai 5)
                    byte? bars = profile.GetSignalBars();

                    // Konversi visual agar enak dilihat
                    if (bars.HasValue)
                    {
                        string visualBars = new string('█', bars.Value) + new string('░', 5 - bars.Value);
                        return $"{visualBars} ({bars.Value}/5)";
                    }
                }
                return "N/A (Bukan Wi-Fi)";
            }
            catch
            {
                return "Error";
            }
        }
    }
}