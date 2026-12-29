using System.Diagnostics;
using System.ComponentModel;
using System.IO;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using System.Windows.Media.Imaging;
using NAudio.Wave;
using NAudio.CoreAudioApi;
using QRCoder;
using AudioLink.Audio.Mixing;
using AudioLink.Core.Models;
using AudioLink.Windows;
using AudioLink.Windows.Capture;

namespace AudioLink.Desktop;

public partial class MainWindow : Window
{
    private readonly DispatcherTimer _timer;
    private readonly HttpClient _localServerClient = CreateLocalServerClient();
    private readonly HttpClient _lanProbeClient = CreateLanProbeClient();
    private readonly SemaphoreSlim _localServerGate = new(1, 1);
    private readonly ProcessSourceCatalog _processSourceCatalog = new();
    private readonly List<ApplicationSourceOption> _applicationOptions = [];
    private readonly List<ApplicationCaptureChannel> _applicationChannels = [];
    private Process? _localServerProcess;
    private CancellationTokenSource? _audioProcessingCts;
    private Task? _audioProcessingTask;
    private WasapiCaptureSource? _systemCapture;
    private WasapiCaptureSource? _inputCapture;
    private NativeAudioBridgeClient? _nativeBridge;
    private NativeCaptureMixer? _nativeMixer;
    private WasapiOut? _monitorOutput;
    private BufferedWaveProvider? _monitorBuffer;
    private bool _includeInput;
    private bool _loadingInputDevices;
    private bool _ignoringModeChange;
    private float _lastSystemPeak;
    private float _lastInputPeak;
    private float _lastOutputPeak;
    private float _masterGain = 1f;
    private double _systemPeakHold;
    private double _inputPeakHold;
    private double _outputPeakHold;
    private double _systemMeterVisual;
    private double _inputMeterVisual;
    private double _outputMeterVisual;

    public MainWindow()
    {
        InitializeComponent();
        Loaded += MainWindow_Loaded;
        Volatile.Write(ref _masterGain, (float)(MasterSlider.Value / 100d));
        NativeServerUrlTextBox.Text = Environment.GetEnvironmentVariable("AUDIOLINK_SERVER_URL")
            ?? NativeServerUrlTextBox.Text;

        LoadInputDevices();
        RefreshApplicationSources();
        UpdateApplicationCaptureAvailability();
        UpdateModeVisuals();
        _ = RefreshConnectionInfoAsync();

        _timer = new DispatcherTimer(DispatcherPriority.Render)
        {
            Interval = TimeSpan.FromMilliseconds(16),
        };
        _timer.Tick += (_, _) => RefreshLevels();
        _timer.Start();
    }

    private void MainWindow_Loaded(object sender, RoutedEventArgs e)
    {
        Loaded -= MainWindow_Loaded;
        if (!File.Exists(GetTutorialMarkerPath()))
        {
            ShowTutorial(markAsSeen: true);
        }
    }

    private void TutorialButton_Click(object sender, RoutedEventArgs e)
    {
        ShowTutorial(markAsSeen: false);
    }

    private void ShowTutorial(bool markAsSeen)
    {
        var tutorial = new TutorialWindow
        {
            Owner = this,
        };
        tutorial.ShowDialog();
        if (markAsSeen)
        {
            try
            {
                var markerPath = GetTutorialMarkerPath();
                Directory.CreateDirectory(Path.GetDirectoryName(markerPath)!);
                File.WriteAllText(markerPath, DateTime.UtcNow.ToString("O"));
            }
            catch
            {
                // A falha ao salvar a preferência não pode impedir o uso do AudioLink.
            }
        }
    }

    private static string GetTutorialMarkerPath() =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AudioLink", "tutorial-v1-seen");

    private void NativeCaptureButton_Click(object sender, RoutedEventArgs e)
    {
        if (_systemCapture?.IsRunning == true || _applicationChannels.Count > 0)
        {
            StopNativeCapture();
            SetIdleState();
            return;
        }

        try
        {
            StartNativeCapture();
        }
        catch (Exception exception)
        {
            StopNativeCapture();
            SetErrorState("Não foi possível iniciar o áudio", exception.Message);
        }
    }

    private void StartNativeCapture()
    {
        StopNativeCapture();

        _includeInput = ComputerAndInputRadio.IsChecked == true;
        var useApplicationMixer = SeparateApplicationsCheckBox.IsChecked == true;
        if (useApplicationMixer)
        {
            StartSelectedApplicationCaptures();
        }
        else
        {
            _systemCapture = WasapiCaptureSource.CreateSystemLoopback();
            _systemCapture.CaptureFaulted += Capture_Faulted;
            _systemCapture.Start();
        }

        var format = (_systemCapture?.Format ?? _applicationChannels.FirstOrDefault()?.Capture.Format)
            ?? throw new InvalidOperationException("O som do computador não informou um formato válido.");
        _nativeMixer = new NativeCaptureMixer(format.SampleRate, format.Channels)
        {
            IncludeInput = _includeInput,
        };

        if (_includeInput)
        {
            StartInputCapture();
        }

        NativeCaptureButton.Content = "Parar áudio";
        NativeCaptureButton.Background = new SolidColorBrush(Color.FromRgb(190, 66, 89));
        NativeCaptureButton.BorderBrush = new SolidColorBrush(Color.FromRgb(255, 126, 145));
        StatusText.Text = "Áudio ativo";
        StatusIndicator.Fill = new SolidColorBrush(Color.FromRgb(47, 227, 122));
        NativeCaptureText.Text = _includeInput
            ? "O som do computador e a entrada escolhida estão ativos."
            : "O som do computador está ativo.";
        ConnectionText.Text = "Áudio pronto. Abra o link no celular.";
        UpdateModeVisuals();
        StartAudioProcessing(_systemCapture, _applicationChannels, _nativeMixer);
        _ = RefreshConnectionInfoAsync();
        _ = ConnectNativeBridgeAsync(_systemCapture ?? _applicationChannels[0].Capture);
    }

    private void RefreshConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        _ = RefreshConnectionInfoAsync();
    }

    private async void CopyPhoneLinkButton_Click(object sender, RoutedEventArgs e)
    {
        var phoneUrl = PhoneUrlTextBox.Text.Trim();
        if (!Uri.TryCreate(phoneUrl, UriKind.Absolute, out _))
        {
            return;
        }

        try
        {
            Clipboard.SetText(phoneUrl);
            var previousLabel = CopyPhoneLinkButton.Content;
            CopyPhoneLinkButton.Content = "Copiado!";
            await Task.Delay(1500);
            if (IsVisible)
            {
                CopyPhoneLinkButton.Content = previousLabel;
            }
        }
        catch
        {
            // A URL continua visível para cópia manual caso o clipboard esteja ocupado.
        }
    }

    private async Task RefreshConnectionInfoAsync()
    {
        try
        {
            if (!Uri.TryCreate(NativeServerUrlTextBox.Text.Trim(), UriKind.Absolute, out var configuredUri))
            {
                throw new UriFormatException("Confira o endereço interno do AudioLink.");
            }

            await EnsureLocalServerAsync(configuredUri);
            var serverUri = ToHttpUri(configuredUri);
            var sessionUri = new Uri(serverUri, "api/session");
            using var response = await _localServerClient.GetAsync(sessionUri).ConfigureAwait(false);
            response.EnsureSuccessStatusCode();
            var json = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
            var session = JsonSerializer.Deserialize<TransportSession>(json, new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true,
            });
            var phoneUrl = session?.PhoneUrls?.FirstOrDefault(url => Uri.TryCreate(url, UriKind.Absolute, out _));
            if (string.IsNullOrWhiteSpace(phoneUrl))
            {
                throw new InvalidOperationException("O servidor não encontrou um endereço de rede para o celular.");
            }

            await Dispatcher.InvokeAsync(() =>
            {
                PairingCodeText.Text = session?.PairingCode ?? "indisponível";
                PhoneUrlTextBox.Text = phoneUrl;
                PhoneQrCodeImage.Source = CreateQrCodeImage(phoneUrl);
                PhoneQrCodeImage.Visibility = Visibility.Visible;
                CopyPhoneLinkButton.IsEnabled = true;
                if (_systemCapture?.IsRunning != true)
                {
                    ConnectionText.Text = "Link pronto. Abra-o no celular quando quiser conectar.";
                }
                ConnectionDiagnosticsText.Text = session?.LanAvailable == true
                    ? $"Rede pronta: {session.LanAddresses?.Length ?? 0} endereço(s)"
                    : "Nenhum endereço Wi-Fi encontrado";
            });
        }
        catch (Exception exception)
        {
            LogStartupFailure(exception);
            await Dispatcher.InvokeAsync(() =>
            {
                PairingCodeText.Text = "indisponível";
                PhoneUrlTextBox.Text = "Inicie o servidor local para gerar o link";
                PhoneQrCodeImage.Source = null;
                PhoneQrCodeImage.Visibility = Visibility.Collapsed;
                CopyPhoneLinkButton.IsEnabled = false;
                if (_systemCapture?.IsRunning != true)
                {
                    ConnectionText.Text = "Não foi possível preparar o link. Clique em Atualizar para tentar novamente.";
                }
            });
        }
    }

    private async void TestConnectionButton_Click(object sender, RoutedEventArgs e)
    {
        TestConnectionButton.IsEnabled = false;
        ConnectionDiagnosticsText.Text = "Testando o caminho do celular...";
        try
        {
            if (!Uri.TryCreate(NativeServerUrlTextBox.Text.Trim(), UriKind.Absolute, out var configuredUri))
            {
                throw new UriFormatException("Endereço interno inválido.");
            }

            await EnsureLocalServerAsync(configuredUri);
            using var response = await _localServerClient.GetAsync(new Uri(ToHttpUri(configuredUri), "api/session"));
            response.EnsureSuccessStatusCode();
            var session = JsonSerializer.Deserialize<TransportSession>(
                await response.Content.ReadAsStringAsync(),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            var phoneUrl = session?.PhoneUrls?.FirstOrDefault(url => Uri.TryCreate(url, UriKind.Absolute, out _));
            if (string.IsNullOrWhiteSpace(phoneUrl))
            {
                throw new InvalidOperationException("O Windows não informou um endereço privado para o celular.");
            }

            using var phoneResponse = await _lanProbeClient.GetAsync(phoneUrl);
            phoneResponse.EnsureSuccessStatusCode();
            ConnectionDiagnosticsText.Text = "OK: o link respondeu pela rede local";
            ConnectionText.Text = "O caminho local está funcionando. Se o telefone não abrir, libere a rede privada no firewall.";
        }
        catch (Exception exception)
        {
            LogStartupFailure(exception);
            ConnectionDiagnosticsText.Text = "Falha no caminho local";
            ConnectionText.Text = "A rede não respondeu. Use 'Liberar rede privada' e confira se o Wi-Fi não é de visitantes.";
        }
        finally
        {
            TestConnectionButton.IsEnabled = true;
        }
    }

    private void AllowFirewallButton_Click(object sender, RoutedEventArgs e)
    {
        if (!Uri.TryCreate(NativeServerUrlTextBox.Text.Trim(), UriKind.Absolute, out var configuredUri))
        {
            return;
        }

        var port = configuredUri.IsDefaultPort ? 4179 : configuredUri.Port;
        AllowFirewallButton.IsEnabled = false;
        try
        {
            var ruleName = $"AudioLink-Private-{port}";
            var command = $"$r=Get-NetFirewallRule -Name '{ruleName}' -ErrorAction SilentlyContinue; "
                + $"if ($r) {{ Set-NetFirewallRule -Name '{ruleName}' -Enabled True -Profile Private -Action Allow }} "
                + $"else {{ New-NetFirewallRule -Name '{ruleName}' -DisplayName 'AudioLink - rede privada' -Direction Inbound -Action Allow -Protocol TCP -LocalPort {port} -Profile Private | Out-Null }}";
            var startInfo = new ProcessStartInfo
            {
                FileName = "powershell.exe",
                UseShellExecute = true,
                Verb = "runas",
                WindowStyle = ProcessWindowStyle.Hidden,
            };
            startInfo.ArgumentList.Add("-NoProfile");
            startInfo.ArgumentList.Add("-ExecutionPolicy");
            startInfo.ArgumentList.Add("Bypass");
            startInfo.ArgumentList.Add("-Command");
            startInfo.ArgumentList.Add(command);
            using var process = Process.Start(startInfo);
            process?.WaitForExit();
            if (process is null || process.ExitCode != 0)
            {
                throw new InvalidOperationException("O Windows não confirmou a regra de rede privada.");
            }

            ConnectionDiagnosticsText.Text = "Firewall liberado para a rede privada";
            ConnectionText.Text = "Agora tente abrir o link no celular. A regra vale somente para esta porta em redes privadas.";
        }
        catch (Win32Exception)
        {
            ConnectionDiagnosticsText.Text = "Permissão não concedida";
            ConnectionText.Text = "A alteração foi cancelada. Permita a regra somente em uma rede privada confiável.";
        }
        catch (Exception exception)
        {
            LogStartupFailure(exception);
            ConnectionDiagnosticsText.Text = "Não foi possível liberar o firewall";
        }
        finally
        {
            AllowFirewallButton.IsEnabled = true;
        }
    }

    private async Task EnsureLocalServerAsync(Uri configuredUri)
    {
        if (!IsLoopbackHost(configuredUri.Host))
        {
            throw new InvalidOperationException("O servidor interno do AudioLink precisa permanecer no próprio computador.");
        }

        await _localServerGate.WaitAsync();
        try
        {
            if (await IsLocalServerReadyAsync(configuredUri))
            {
                return;
            }

            if (!IsLoopbackHost(configuredUri.Host)
                || !string.Equals(configuredUri.Scheme, "https", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("O servidor local não está disponível para iniciar automaticamente.");
            }

            var projectRoot = FindProjectRoot();
            if (projectRoot is null)
            {
                throw new InvalidOperationException("Não encontrei o servidor local do AudioLink nesta instalação.");
            }

            _localServerProcess = StartLocalServer(projectRoot, configuredUri);
            var deadline = DateTime.UtcNow.AddSeconds(10);
            while (DateTime.UtcNow < deadline)
            {
                await Task.Delay(300);
                if (await IsLocalServerReadyAsync(configuredUri))
                {
                    return;
                }
            }

            throw new InvalidOperationException("O servidor local não respondeu a tempo.");
        }
        finally
        {
            _localServerGate.Release();
        }
    }

    private async Task<bool> IsLocalServerReadyAsync(Uri configuredUri)
    {
        try
        {
            var serverUri = ToHttpUri(configuredUri);
            using var response = await _localServerClient.GetAsync(new Uri(serverUri, "api/session"));
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException)
        {
            return false;
        }
        catch (TaskCanceledException)
        {
            return false;
        }
    }

    private static string? FindProjectRoot()
    {
        var configuredRoot = Environment.GetEnvironmentVariable("AUDIOLINK_PROJECT_ROOT");
        if (!string.IsNullOrWhiteSpace(configuredRoot)
            && File.Exists(Path.Combine(configuredRoot, "demo", "server.mjs"))
            && File.Exists(Path.Combine(configuredRoot, "scripts", "start-demo.ps1")))
        {
            return configuredRoot;
        }

        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "demo", "server.mjs"))
                && File.Exists(Path.Combine(directory.FullName, "scripts", "start-demo.ps1")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        return null;
    }

    private static Process StartLocalServer(string projectRoot, Uri configuredUri)
    {
        var port = configuredUri.IsDefaultPort ? 4179 : configuredUri.Port;
        var scriptPath = Path.Combine(projectRoot, "scripts", "start-demo.ps1");
        var pidDirectory = Path.Combine(Path.GetTempPath(), "AudioLink-Codex");
        Directory.CreateDirectory(pidDirectory);
        var pidPath = Path.Combine(pidDirectory, $"server-{Guid.NewGuid():N}.pid");
        var startInfo = new ProcessStartInfo
        {
            FileName = "powershell.exe",
            WorkingDirectory = projectRoot,
            UseShellExecute = false,
            CreateNoWindow = true,
            WindowStyle = ProcessWindowStyle.Hidden,
        };
        startInfo.ArgumentList.Add("-NoProfile");
        startInfo.ArgumentList.Add("-ExecutionPolicy");
        startInfo.ArgumentList.Add("Bypass");
        startInfo.ArgumentList.Add("-File");
        startInfo.ArgumentList.Add(scriptPath);
        startInfo.ArgumentList.Add("-Port");
        startInfo.ArgumentList.Add(port.ToString());
        startInfo.ArgumentList.Add("-BindAddress");
        startInfo.ArgumentList.Add("0.0.0.0");
        startInfo.ArgumentList.Add("-Https");
        startInfo.ArgumentList.Add("-PidPath");
        startInfo.ArgumentList.Add(pidPath);

        try
        {
            using var launcher = Process.Start(startInfo)
                ?? throw new InvalidOperationException("Não foi possível iniciar o servidor local do AudioLink.");
            launcher.WaitForExit();
            if (launcher.ExitCode != 0)
            {
                throw new InvalidOperationException("Não foi possível iniciar o servidor local do AudioLink.");
            }

            var deadline = DateTime.UtcNow.AddSeconds(3);
            var pidText = string.Empty;
            var serverPid = 0;
            while (DateTime.UtcNow < deadline)
            {
                try
                {
                    if (File.Exists(pidPath))
                    {
                        pidText = File.ReadAllText(pidPath).Trim();
                        if (int.TryParse(pidText, out serverPid))
                        {
                            break;
                        }
                    }
                }
                catch (IOException)
                {
                    // O PowerShell ainda pode estar terminando a escrita do PID.
                }

                Thread.Sleep(50);
            }

            if (serverPid <= 0)
            {
                throw new InvalidOperationException("O servidor local do AudioLink não informou um processo válido.");
            }

            return Process.GetProcessById(serverPid);
        }
        finally
        {
            try
            {
                File.Delete(pidPath);
            }
            catch (IOException)
            {
                // O arquivo temporário será substituído na próxima execução.
            }
        }
    }

    private void StartInputCapture()
    {
        if (_inputCapture?.IsRunning == true)
        {
            return;
        }

        var device = InputDeviceComboBox.SelectedItem as WasapiDeviceInfo;
        if (device is null)
        {
            throw new InvalidOperationException("Nenhum microfone ou interface foi encontrado.");
        }

        var capture = WasapiCaptureSource.CreateInput(device.Id, "physical-input");
        capture.CaptureFaulted += Capture_Faulted;
        try
        {
            capture.Start();
            _inputCapture = capture;
        }
        catch
        {
            capture.CaptureFaulted -= Capture_Faulted;
            capture.Dispose();
            throw;
        }
    }

    private void RefreshApplicationButton_Click(object sender, RoutedEventArgs e)
    {
        if (_systemCapture?.IsRunning == true || _applicationChannels.Count > 0)
        {
            return;
        }

        RefreshApplicationSources();
    }

    private void SeparateApplicationsCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        var enabled = SeparateApplicationsCheckBox.IsChecked == true;
        ApplicationSourcesPanel.IsEnabled = enabled;
        ApplicationMixerStatusText.Text = enabled
            ? "Marque os aplicativos e ajuste os volumes antes de iniciar o áudio."
            : "Ative a separação para escolher os aplicativos.";
    }

    private void RefreshApplicationSources()
    {
        _applicationOptions.Clear();
        ApplicationSourcesPanel.Children.Clear();
        var sources = _processSourceCatalog.Discover();

        foreach (var source in sources)
        {
            var selection = new CheckBox
            {
                Content = source.DisplayName,
                Foreground = new SolidColorBrush(Color.FromRgb(217, 230, 255)),
                VerticalAlignment = VerticalAlignment.Center,
                IsChecked = false,
            };
            var gain = new Slider
            {
                Minimum = 0,
                Maximum = 150,
                Value = 100,
                Width = 130,
                Margin = new Thickness(12, 0, 8, 0),
                IsEnabled = false,
            };
            var value = new TextBlock
            {
                Text = "100%",
                Foreground = new SolidColorBrush(Color.FromRgb(140, 194, 255)),
                Width = 42,
                VerticalAlignment = VerticalAlignment.Center,
            };
            var meter = new ProgressBar
            {
                Minimum = 0,
                Maximum = 100,
                Width = 90,
                Height = 8,
                Margin = new Thickness(10, 0, 10, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            var option = new ApplicationSourceOption(source, selection, gain, meter);
            selection.Checked += (_, _) =>
            {
                gain.IsEnabled = true;
                option.IsSelected = true;
            };
            selection.Unchecked += (_, _) =>
            {
                gain.IsEnabled = false;
                option.IsSelected = false;
            };
            gain.ValueChanged += (_, args) =>
            {
                value.Text = $"{args.NewValue:0}%";
                option.GainFactor = (float)(args.NewValue / 100d);
            };

            var row = new DockPanel { Margin = new Thickness(0, 4, 0, 4), LastChildFill = false };
            DockPanel.SetDock(value, Dock.Right);
            DockPanel.SetDock(gain, Dock.Right);
            DockPanel.SetDock(meter, Dock.Right);
            row.Children.Add(value);
            row.Children.Add(gain);
            row.Children.Add(meter);
            row.Children.Add(selection);
            ApplicationSourcesPanel.Children.Add(row);
            _applicationOptions.Add(option);
        }

        ApplicationMixerStatusText.Text = sources.Count == 0
            ? "Nenhum aplicativo com janela foi encontrado. Abra o programa e clique em Atualizar."
            : $"{sources.Count} aplicativo(s) disponível(is). Aplicativos silenciosos também podem aparecer aqui.";
    }

    private void StartSelectedApplicationCaptures()
    {
        if (!ProcessLoopbackCapabilityDetector.Detect().IsSupported)
        {
            throw new PlatformNotSupportedException("A separação por aplicativo exige Windows build 20348 ou superior.");
        }

        foreach (var option in _applicationOptions.Where(option => option.Selection.IsChecked == true))
        {
            var processId = option.Source.ProcessIds.FirstOrDefault();
            if (processId <= 0)
            {
                continue;
            }

            var capture = WasapiCaptureSource.CreateProcessLoopback(processId, option.Source.Id);
            capture.CaptureFaulted += Capture_Faulted;
            try
            {
                capture.Start();
                _applicationChannels.Add(new ApplicationCaptureChannel(option, capture));
            }
            catch
            {
                capture.CaptureFaulted -= Capture_Faulted;
                capture.Dispose();
                throw;
            }
        }

        if (_applicationChannels.Count == 0)
        {
            throw new InvalidOperationException("Marque pelo menos um aplicativo antes de iniciar o áudio.");
        }
    }

    private void StopInputCapture()
    {
        if (_inputCapture is null)
        {
            _nativeMixer?.ClearInput();
            return;
        }

        _inputCapture.CaptureFaulted -= Capture_Faulted;
        _inputCapture.Dispose();
        _inputCapture = null;
        _nativeMixer?.ClearInput();
        _lastInputPeak = 0f;
    }

    private void CaptureMode_Checked(object sender, RoutedEventArgs e)
    {
        if (_ignoringModeChange || ComputerAndInputRadio is null || InputDevicePanel is null)
        {
            return;
        }

        _includeInput = ComputerAndInputRadio.IsChecked == true;
        UpdateModeVisuals();

        if (_systemCapture?.IsRunning == true || _applicationChannels.Count > 0)
        {
            try
            {
                ApplyCaptureMode();
                _ = SendCaptureModeToBrowserAsync();
            }
            catch (Exception exception)
            {
                SetComputerOnlyMode();
                _ = SendCaptureModeToBrowserAsync();
                SetErrorState("A entrada não pôde ser ativada", exception.Message);
            }
        }
    }

    private void ApplyCaptureMode()
    {
        if (_nativeMixer is null)
        {
            return;
        }

        if (_includeInput)
        {
            StartInputCapture();
        }
        else
        {
            StopInputCapture();
        }

        _nativeMixer.IncludeInput = _includeInput;
        NativeCaptureText.Text = _includeInput
            ? "O som do computador e a entrada escolhida estão ativos."
            : "O som do computador está ativo.";
    }

    private void InputDeviceComboBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loadingInputDevices || !_includeInput || (_systemCapture?.IsRunning != true && _applicationChannels.Count == 0))
        {
            return;
        }

        try
        {
            StopInputCapture();
            StartInputCapture();
            NativeCaptureText.Text = "A nova entrada foi ativada junto ao som do computador.";
        }
        catch (Exception exception)
        {
            SetErrorState("Não foi possível usar esta entrada", exception.Message);
        }
    }

    private void RefreshInputButton_Click(object sender, RoutedEventArgs e)
    {
        var selectedId = (InputDeviceComboBox.SelectedItem as WasapiDeviceInfo)?.Id;
        LoadInputDevices(selectedId);
    }

    private void LoadInputDevices(string? preferredId = null)
    {
        _loadingInputDevices = true;
        try
        {
            var devices = WasapiDeviceCatalog.EnumerateInputs();
            InputDeviceComboBox.ItemsSource = devices;
            var selected = devices.FirstOrDefault(device => string.Equals(device.Id, preferredId, StringComparison.OrdinalIgnoreCase))
                ?? devices.FirstOrDefault(device => device.IsDefault)
                ?? devices.FirstOrDefault();
            InputDeviceComboBox.SelectedItem = selected;
            InputDeviceComboBox.IsEnabled = devices.Count > 0;
            RefreshInputButton.IsEnabled = true;
        }
        catch
        {
            InputDeviceComboBox.ItemsSource = Array.Empty<WasapiDeviceInfo>();
            InputDeviceComboBox.IsEnabled = false;
            NativeCaptureText.Text = "Nenhum microfone ou interface disponível neste computador.";
            FooterText.Text = "Não foi possível listar as entradas de áudio.";
        }
        finally
        {
            _loadingInputDevices = false;
        }
    }

    private void RefreshLevels()
    {
        foreach (var channel in _applicationChannels)
        {
            channel.Option.Meter.Value = ToVisualPercent(channel.LastPeak);
        }
        var systemPeak = Volatile.Read(ref _lastSystemPeak);
        var inputPeak = Volatile.Read(ref _lastInputPeak);
        var outputPeak = Volatile.Read(ref _lastOutputPeak);
        var includeInput = _includeInput;

        UpdateMeterVisual(SystemMeter, SystemMeterFill, SystemPeakMarker, systemPeak, ref _systemMeterVisual, ref _systemPeakHold);
        UpdateMeterVisual(InputMeter, InputMeterFill, InputPeakMarker, includeInput ? inputPeak : 0f, ref _inputMeterVisual, ref _inputPeakHold);
        UpdateMeterVisual(OutputMeter, OutputMeterFill, OutputPeakMarker, outputPeak, ref _outputMeterVisual, ref _outputPeakHold);

        SetTextIfChanged(SystemLevelText, FormatLevel(systemPeak));
        SetTextIfChanged(InputLevelText, includeInput ? FormatLevel(inputPeak) : "Não incluído");
        SetTextIfChanged(OutputLevelText, FormatLevel(outputPeak));
        SetTextIfChanged(OutputSignalText, outputPeak <= 0.00001f ? "sem sinal" : "sinal recebido");
        SetTextIfChanged(MeterStatusText, _systemCapture?.IsRunning == true || _applicationChannels.Count > 0
            ? (outputPeak <= 0.00001f ? "sem sinal" : "ao vivo")
            : "parado");

        if ((_systemCapture?.IsRunning == true || _applicationChannels.Count > 0) && _nativeBridge is not null)
        {
            SetTextIfChanged(ConnectionText, _nativeBridge.IsConnected
                ? "Áudio ativo. Abra o link no celular."
                : "Áudio ativo. Aguardando o celular.");
        }
    }

    private void StartAudioProcessing(WasapiCaptureSource? systemCapture, IReadOnlyList<ApplicationCaptureChannel> applicationChannels, NativeCaptureMixer mixer)
    {
        var cancellation = new CancellationTokenSource();
        _audioProcessingCts = cancellation;
        _audioProcessingTask = Task.Run(
            () => ProcessAudioLoopAsync(systemCapture, applicationChannels, mixer, cancellation.Token),
            CancellationToken.None);
    }

    private async Task ProcessAudioLoopAsync(
        WasapiCaptureSource? systemCapture,
        IReadOnlyList<ApplicationCaptureChannel> applicationChannels,
        NativeCaptureMixer mixer,
        CancellationToken cancellationToken)
    {
        try
        {
            while (!cancellationToken.IsCancellationRequested)
            {
                var processedFrame = false;
                AudioCaptureFrame? latestInputFrame = null;

                var inputCapture = Volatile.Read(ref _inputCapture);
                while (inputCapture?.TryRead(out var inputFrame) == true && inputFrame is not null)
                {
                    Volatile.Write(ref _lastInputPeak, AudioMeter.Measure(inputFrame.Samples).Peak);
                    mixer.AddInput(inputFrame);
                    latestInputFrame = inputFrame;
                    processedFrame = true;
                }

                if (systemCapture is not null)
                {
                    while (systemCapture.TryRead(out var computerFrame) && computerFrame is not null)
                    {
                        Volatile.Write(ref _lastSystemPeak, AudioMeter.Measure(computerFrame.Samples).Peak);
                        var mixedFrame = mixer.Mix(computerFrame, Volatile.Read(ref _masterGain));
                        PublishMixedFrame(mixedFrame);
                        processedFrame = true;
                    }
                }
                else
                {
                    var channels = new List<MixChannel>();
                    foreach (var channel in applicationChannels)
                    {
                        if (channel.Capture.TryRead(out var frame) && frame is not null)
                        {
                            channel.LastPeak = AudioMeter.Measure(frame.Samples).Peak;
                            channels.Add(new MixChannel(
                                channel.Option.Source.Id,
                                frame.Samples,
                                frame.SampleRate,
                                frame.Channels,
                                channel.Option.GainFactor,
                                !channel.Option.IsSelected));
                        }
                    }

                    if (latestInputFrame is not null && _includeInput)
                    {
                        channels.Add(new MixChannel(
                            "physical-input",
                            latestInputFrame.Samples,
                            latestInputFrame.SampleRate,
                            latestInputFrame.Channels,
                            1f,
                            false));
                    }

                    if (channels.Count > 0)
                    {
                        var result = AudioMixer.Mix(channels, Volatile.Read(ref _masterGain));
                        foreach (var channel in applicationChannels)
                        {
                            if (result.PostFader.TryGetValue(channel.Option.Source.Id, out var post))
                            {
                                channel.LastPeak = post.Peak;
                            }
                        }
                        Volatile.Write(ref _lastSystemPeak, channels.Max(channel => AudioMeter.Measure(channel.Samples.Span).Peak));
                        PublishMixedFrame(new AudioCaptureFrame(
                            "application-mix",
                            result.Samples,
                            result.SampleRate,
                            result.Channels,
                            Stopwatch.GetTimestamp()));
                        processedFrame = true;
                    }
                }

                if (!processedFrame)
                {
                    await Task.Delay(2, cancellationToken).ConfigureAwait(false);
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            _ = Dispatcher.BeginInvoke(() => SetErrorState("O áudio foi interrompido", exception.Message));
        }
    }

    private void PublishMixedFrame(AudioCaptureFrame mixedFrame)
    {
        Volatile.Write(ref _lastOutputPeak, AudioMeter.Measure(mixedFrame.Samples).Peak);
        AddToLocalMonitor(mixedFrame);
        Volatile.Read(ref _nativeBridge)?.TryEnqueue(mixedFrame);
    }

    private void StopAudioProcessing()
    {
        var cancellation = Interlocked.Exchange(ref _audioProcessingCts, null);
        var processingTask = Interlocked.Exchange(ref _audioProcessingTask, null);
        cancellation?.Cancel();

        if (processingTask is not null)
        {
            try
            {
                processingTask.GetAwaiter().GetResult();
            }
            catch (OperationCanceledException)
            {
            }
        }

        cancellation?.Dispose();
    }

    private static void SetTextIfChanged(TextBlock textBlock, string value)
    {
        if (!string.Equals(textBlock.Text, value, StringComparison.Ordinal))
        {
            textBlock.Text = value;
        }
    }

    private void Meter_SizeChanged(object sender, SizeChangedEventArgs e)
    {
        UpdateMeterVisuals();
    }

    private void UpdateMeterVisuals()
    {
        UpdateMeterVisual(SystemMeter, SystemMeterFill, SystemPeakMarker, Volatile.Read(ref _lastSystemPeak), ref _systemMeterVisual, ref _systemPeakHold);
        UpdateMeterVisual(InputMeter, InputMeterFill, InputPeakMarker, _includeInput ? Volatile.Read(ref _lastInputPeak) : 0f, ref _inputMeterVisual, ref _inputPeakHold);
        UpdateMeterVisual(OutputMeter, OutputMeterFill, OutputPeakMarker, Volatile.Read(ref _lastOutputPeak), ref _outputMeterVisual, ref _outputPeakHold);
    }

    private static void UpdateMeterVisual(
        Grid track,
        Border fill,
        Border peakMarker,
        float peak,
        ref double visualPercent,
        ref double peakHold)
    {
        var targetPercent = ToVisualPercent(peak);
        visualPercent += (targetPercent - visualPercent) * 0.45d;
        if (Math.Abs(targetPercent - visualPercent) < 0.1d)
        {
            visualPercent = targetPercent;
        }

        peakHold = targetPercent >= peakHold
            ? targetPercent
            : Math.Max(targetPercent, peakHold - 0.42d);

        var innerWidth = Math.Max(0d, track.ActualWidth - 4d);
        fill.Width = innerWidth * visualPercent / 100d;

        if (track.ActualWidth <= peakMarker.Width || peakHold <= 0.1d)
        {
            peakMarker.Visibility = Visibility.Hidden;
            return;
        }

        peakMarker.Visibility = Visibility.Visible;
        var maxLeft = Math.Max(0d, track.ActualWidth - peakMarker.Width);
        var markerLeft = Math.Clamp(2d + innerWidth * peakHold / 100d, 0d, maxLeft);
        Canvas.SetLeft(peakMarker, markerLeft);
    }

    private async Task ConnectNativeBridgeAsync(WasapiCaptureSource capture)
    {
        const int maxAttempts = 4;
        for (var attempt = 1; attempt <= maxAttempts; attempt++)
        {
            var isActiveCapture = ReferenceEquals(_systemCapture, capture)
                || _applicationChannels.Any(channel => ReferenceEquals(channel.Capture, capture));
            if (!isActiveCapture || !capture.IsRunning)
            {
                return;
            }

            try
            {
                var format = capture.Format
                    ?? throw new InvalidOperationException("O som do computador ainda não está pronto.");
                if (!Uri.TryCreate(NativeServerUrlTextBox.Text.Trim(), UriKind.Absolute, out var serverUri))
                {
                    throw new UriFormatException("Confira o endereço do AudioLink.");
                }

                await EnsureLocalServerAsync(serverUri);
                var bridge = new NativeAudioBridgeClient();
                bridge.Faulted += NativeBridge_Faulted;
                bridge.ControlReceived += NativeBridge_ControlReceived;
                await bridge.ConnectAsync(serverUri, capture.SourceId, format.SampleRate, format.Channels);

                isActiveCapture = ReferenceEquals(_systemCapture, capture)
                    || _applicationChannels.Any(channel => ReferenceEquals(channel.Capture, capture));
                if (!isActiveCapture || !capture.IsRunning)
                {
                    bridge.Faulted -= NativeBridge_Faulted;
                    bridge.ControlReceived -= NativeBridge_ControlReceived;
                    await bridge.DisposeAsync();
                    return;
                }

                var previous = Interlocked.Exchange(ref _nativeBridge, bridge);
                if (previous is not null)
                {
                    previous.Faulted -= NativeBridge_Faulted;
                    previous.ControlReceived -= NativeBridge_ControlReceived;
                    _ = previous.DisposeAsync().AsTask();
                }

                await bridge.SendCaptureModeAsync(_includeInput ? "computer-mic" : "computer");
                NativeCaptureText.Text = "Áudio pronto para o celular.";
                return;
            }
            catch (Exception exception)
            {
                LogStartupFailure(exception);
                if (attempt < maxAttempts)
                {
                    NativeCaptureText.Text = $"Reconectando envio de áudio ao servidor local ({attempt}/{maxAttempts})...";
                    await Task.Delay(TimeSpan.FromSeconds(attempt));
                    continue;
                }

                NativeCaptureText.Text = "Áudio ativo no PC, mas a ponte local não conectou. Clique em Parar áudio e Iniciar áudio novamente.";
                ConnectionText.Text = "Não foi possível preparar a conexão de áudio. Clique em Atualizar e tente novamente.";
            }
        }
    }

    private void NativeBridge_ControlReceived(object? sender, NativeCaptureControl control)
    {
        Dispatcher.BeginInvoke(() =>
        {
            var includeInput = control.Mode == "computer-mic";
            _ignoringModeChange = true;
            ComputerOnlyRadio.IsChecked = !includeInput;
            ComputerAndInputRadio.IsChecked = includeInput;
            _ignoringModeChange = false;
            _includeInput = includeInput;
            UpdateModeVisuals();

            if (_systemCapture?.IsRunning == true)
            {
                try
                {
                    ApplyCaptureMode();
                }
                catch (Exception exception)
                {
                    SetComputerOnlyMode();
                    _ = SendCaptureModeToBrowserAsync();
                    SetErrorState("A entrada não pôde ser ativada", exception.Message);
                }
            }
        });
    }

    private async Task SendCaptureModeToBrowserAsync()
    {
        if (_nativeBridge is null)
        {
            return;
        }

        try
        {
            await _nativeBridge.SendCaptureModeAsync(_includeInput ? "computer-mic" : "computer");
        }
        catch
        {
            // A conexão pode estar fechando enquanto o usuário troca a opção.
        }
    }

    private void Capture_Faulted(object? sender, Exception exception)
    {
        Dispatcher.BeginInvoke(() => SetErrorState("O áudio foi interrompido", exception.Message));
    }

    private void NativeBridge_Faulted(object? sender, Exception exception)
    {
        LogStartupFailure(exception);
        Dispatcher.BeginInvoke(() =>
        {
            var activeCapture = _systemCapture ?? _applicationChannels.FirstOrDefault()?.Capture;
            if (activeCapture?.IsRunning == true)
            {
                NativeCaptureText.Text = "Conexão local do áudio caiu; reconectando automaticamente...";
                _ = ConnectNativeBridgeAsync(activeCapture);
                return;
            }

            NativeCaptureText.Text = "Áudio ativo, mas a conexão com o celular foi encerrada.";
            ConnectionText.Text = "Abra novamente o link no celular para reconectar.";
        });
    }

    private void MasterSlider_ValueChanged(object sender, RoutedPropertyChangedEventArgs<double> e)
    {
        Volatile.Write(ref _masterGain, (float)(e.NewValue / 100d));
        if (MasterValueText is not null)
        {
            MasterValueText.Text = $"{e.NewValue:0}%";
        }
    }

    private void UpdateModeVisuals()
    {
        InputDevicePanel.Visibility = _includeInput ? Visibility.Visible : Visibility.Collapsed;
        FooterText.Text = _includeInput
            ? "O som do computador e a entrada escolhida serão enviados juntos."
            : "O som do computador será enviado pela rede local.";
        InputLevelText.Text = _includeInput ? FormatLevel(_lastInputPeak) : "Não incluído";
        if (_nativeMixer is not null)
        {
            _nativeMixer.IncludeInput = _includeInput;
        }
    }

    private void UpdateApplicationCaptureAvailability()
    {
        var capability = ProcessLoopbackCapabilityDetector.Detect();
        ApplicationCaptureStatusText.Text = capability.IsSupported
            ? "Este Windows permite separar aplicativos. A captura nativa está disponível para a próxima etapa de seleção e mixagem por aplicativo."
            : "Neste computador, o AudioLink envia o som geral. Para separar Opera, REAPER e outros aplicativos, é necessário um Windows compatível com captura individual por aplicativo.";
    }

    private void SetComputerOnlyMode()
    {
        _ignoringModeChange = true;
        ComputerOnlyRadio.IsChecked = true;
        ComputerAndInputRadio.IsChecked = false;
        _ignoringModeChange = false;
        _includeInput = false;
        UpdateModeVisuals();
        _nativeMixer?.ClearInput();
        StopInputCapture();

        foreach (var channel in _applicationChannels)
        {
            channel.Capture.CaptureFaulted -= Capture_Faulted;
            channel.Capture.Dispose();
        }
        _applicationChannels.Clear();
    }

    private void SetIdleState()
    {
        MonitorAudioCheckBox.IsChecked = false;
        NativeCaptureButton.Content = "Iniciar áudio";
        NativeCaptureButton.Background = new SolidColorBrush(Color.FromRgb(45, 131, 255));
        NativeCaptureButton.BorderBrush = new SolidColorBrush(Color.FromRgb(105, 167, 255));
        StatusText.Text = "Pronto para começar";
        StatusIndicator.Fill = new SolidColorBrush(Color.FromRgb(255, 194, 71));
        NativeCaptureText.Text = "O áudio está parado.";
        ConnectionText.Text = "Abra o link no celular quando quiser conectar.";
        _lastSystemPeak = 0f;
        _lastInputPeak = 0f;
        _lastOutputPeak = 0f;
        _systemPeakHold = 0d;
        _inputPeakHold = 0d;
        _outputPeakHold = 0d;
        _systemMeterVisual = 0d;
        _inputMeterVisual = 0d;
        _outputMeterVisual = 0d;
        UpdateMeterVisuals();
    }

    private void SetErrorState(string title, string detail)
    {
        StatusText.Text = title;
        StatusIndicator.Fill = new SolidColorBrush(Color.FromRgb(255, 83, 100));
        NativeCaptureText.Text = $"{title}: {detail}";
    }

    private void StopNativeCapture()
    {
        StopAudioProcessing();
        StopLocalMonitor();

        var bridge = _nativeBridge;
        _nativeBridge = null;
        if (bridge is not null)
        {
            bridge.Faulted -= NativeBridge_Faulted;
            bridge.ControlReceived -= NativeBridge_ControlReceived;
            _ = bridge.DisposeAsync().AsTask();
        }

        StopInputCapture();

        if (_systemCapture is not null)
        {
            _systemCapture.CaptureFaulted -= Capture_Faulted;
            _systemCapture.Dispose();
            _systemCapture = null;
        }

        foreach (var channel in _applicationChannels)
        {
            channel.Capture.CaptureFaulted -= Capture_Faulted;
            channel.Capture.Dispose();
        }
        _applicationChannels.Clear();

        _nativeMixer = null;
    }

    private void MonitorAudioCheckBox_Changed(object sender, RoutedEventArgs e)
    {
        var activeFormat = _systemCapture?.Format ?? _applicationChannels.FirstOrDefault()?.Capture.Format;
        if (activeFormat is null)
        {
            return;
        }

        try
        {
            if (MonitorAudioCheckBox.IsChecked == true)
            {
                StartLocalMonitor(activeFormat);
            }
            else
            {
                StopLocalMonitor();
            }
        }
        catch (Exception exception)
        {
            MonitorAudioCheckBox.IsChecked = false;
            StopLocalMonitor();
            SetErrorState("Não foi possível ativar a escuta", exception.Message);
        }
    }

    private void StartLocalMonitor(NAudio.Wave.WaveFormat sourceFormat)
    {
        StopLocalMonitor();
        var monitorFormat = NAudio.Wave.WaveFormat.CreateIeeeFloatWaveFormat(sourceFormat.SampleRate, sourceFormat.Channels);
        _monitorBuffer = new BufferedWaveProvider(monitorFormat)
        {
            DiscardOnBufferOverflow = true,
            BufferDuration = TimeSpan.FromMilliseconds(250),
        };
        _monitorOutput = new WasapiOut(AudioClientShareMode.Shared, 30);
        _monitorOutput.Init(_monitorBuffer);
        _monitorOutput.Play();
        NativeCaptureText.Text = "Audio enviado e escuta local ativados.";
    }

    private void AddToLocalMonitor(AudioCaptureFrame frame)
    {
        var buffer = Volatile.Read(ref _monitorBuffer);
        if (buffer is null || frame.Samples.Length == 0)
        {
            return;
        }

        var bytes = MemoryMarshal.AsBytes(frame.Samples.AsSpan());
        buffer.AddSamples(bytes.ToArray(), 0, bytes.Length);
    }

    private void StopLocalMonitor()
    {
        var output = Interlocked.Exchange(ref _monitorOutput, null);
        Interlocked.Exchange(ref _monitorBuffer, null);
        if (output is null)
        {
            return;
        }

        try
        {
            output.Stop();
        }
        finally
        {
            output.Dispose();
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        _timer.Stop();
        StopNativeCapture();
        StopLocalServer();
        _localServerClient.Dispose();
        _lanProbeClient.Dispose();
        base.OnClosed(e);
    }

    private void StopLocalServer()
    {
        var process = Interlocked.Exchange(ref _localServerProcess, null);
        if (process is null)
        {
            return;
        }

        try
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(3000);
            }
        }
        catch (InvalidOperationException)
        {
            // O servidor já pode ter encerrado durante o fechamento da janela.
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // O processo pode ter terminado entre a leitura e o encerramento.
        }
        finally
        {
            process.Dispose();
        }
    }

    private static HttpClient CreateLocalServerClient()
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = static (request, _, _, _) =>
                IsLoopbackHost(request.RequestUri?.Host),
        };
        return new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(2),
        };
    }

    private static HttpClient CreateLanProbeClient()
    {
        var handler = new HttpClientHandler
        {
            ServerCertificateCustomValidationCallback = static (request, _, _, _) =>
                IsLoopbackHost(request.RequestUri?.Host) || IsPrivateLanIPv4(request.RequestUri?.Host),
        };
        return new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(3),
        };
    }

    private static BitmapImage CreateQrCodeImage(string text)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(text, QRCodeGenerator.ECCLevel.M);
        var png = new PngByteQRCode(data).GetGraphic(8);
        using var stream = new MemoryStream(png);
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    private static void LogStartupFailure(Exception exception)
    {
        try
        {
            var logDirectory = Path.Combine(Path.GetTempPath(), "AudioLink-Codex");
            Directory.CreateDirectory(logDirectory);
            var logPath = Path.Combine(logDirectory, "audiolink-startup.log");
            var line = $"{DateTime.UtcNow:O} {exception.GetType().Name}: {exception.Message}{Environment.NewLine}";
            File.AppendAllText(logPath, line);
        }
        catch
        {
            // O log de diagnóstico nunca pode impedir o programa de abrir.
        }
    }

    private static Uri ToHttpUri(Uri uri)
    {
        var scheme = uri.Scheme switch
        {
            "http" => "http",
            "https" => "https",
            "ws" => "http",
            "wss" => "https",
            _ => throw new ArgumentException("O endereço do servidor precisa usar http ou https.", nameof(uri)),
        };

        return new UriBuilder(uri)
        {
            Scheme = scheme,
            Path = uri.AbsolutePath.TrimEnd('/') + "/",
            Query = string.Empty,
        }.Uri;
    }

    private static bool IsLoopbackHost(string? host) =>
        string.Equals(host, "localhost", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "127.0.0.1", StringComparison.OrdinalIgnoreCase)
        || string.Equals(host, "::1", StringComparison.OrdinalIgnoreCase);

    private static bool IsPrivateLanIPv4(string? host)
    {
        if (!System.Net.IPAddress.TryParse(host, out var address)
            || address.AddressFamily != System.Net.Sockets.AddressFamily.InterNetwork)
        {
            return false;
        }

        var bytes = address.GetAddressBytes();
        return bytes[0] == 10
            || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
            || (bytes[0] == 192 && bytes[1] == 168);
    }

    private sealed record TransportSession(
        string? PairingCode,
        string[]? PhoneUrls,
        string[]? LanAddresses,
        int Port,
        bool LanAvailable);

    private sealed class ApplicationSourceOption(
        SourceDescriptor source,
        CheckBox selection,
        Slider gain,
        ProgressBar meter)
    {
        private float _gainFactor = 1f;
        private int _isSelected;

        public SourceDescriptor Source { get; } = source;
        public CheckBox Selection { get; } = selection;
        public Slider Gain { get; } = gain;
        public ProgressBar Meter { get; } = meter;

        public float GainFactor
        {
            get => Volatile.Read(ref _gainFactor);
            set => Volatile.Write(ref _gainFactor, value);
        }

        public bool IsSelected
        {
            get => Volatile.Read(ref _isSelected) != 0;
            set => Volatile.Write(ref _isSelected, value ? 1 : 0);
        }
    }

    private sealed class ApplicationCaptureChannel(ApplicationSourceOption option, WasapiCaptureSource capture)
    {
        public ApplicationSourceOption Option { get; } = option;
        public WasapiCaptureSource Capture { get; } = capture;
        public float LastPeak { get; set; }
    }

    private static double ToVisualPercent(float peak)
    {
        return AudioMeter.Measure(new[] { peak }).VisualPercent;
    }

    private static string FormatLevel(float peak)
    {
        if (peak <= 0.00001f)
        {
            return "Aguardando áudio";
        }

        return peak >= 0.95f ? "Nível alto" : "Áudio recebido";
    }
}
