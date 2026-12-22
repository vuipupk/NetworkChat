using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using ChatClient.Interfaces;
using ChatClient.Services;

namespace ChatClient
{
    public partial class MainWindow : Window
    {
        private IChatClient _client;
        private bool _isClosing;

        public MainWindow()
        {
            InitializeComponent();
            _client = new TcpChatClient();
            AttachClientEvents(_client);

            BtnConnect.Click += BtnConnect_Click;
            BtnDisconnect.Click += BtnDisconnect_Click;
            BtnSend.Click += async (s, e) => await SendMessageAsync();

            TxtMessage.KeyDown += async (s, e) =>
            {
                if (e.Key == Key.Enter)
                {
                    e.Handled = true;
                    await SendMessageAsync();
                }
            };
        }

        private void AttachClientEvents(IChatClient client)
        {
            client.OnMessageReceived += (msg) =>
                Dispatcher.Invoke(() => LstMessages.Items.Add(msg));

            client.OnUserListUpdated += (users) =>
                Dispatcher.Invoke(() =>
                {
                    LstUsers.Items.Clear();
                    foreach (var u in users) LstUsers.Items.Add(u);
                });

            client.OnErrorOccurred += (err) =>
                Dispatcher.Invoke(() => LstMessages.Items.Add($"[{DateTime.Now:HH:mm:ss}] ОШИБКА: {err}"));

            client.OnDisconnected += () =>
                Dispatcher.Invoke(() =>
                {
                    BtnConnect.IsEnabled = true;
                    BtnDisconnect.IsEnabled = false;
                    TxtIp.IsEnabled = true;
                    TxtPort.IsEnabled = true;
                    TxtUsername.IsEnabled = true;
                    LstUsers.Items.Clear();
                });
        }

        private async void BtnConnect_Click(object sender, RoutedEventArgs e)
        {
            if (!int.TryParse(TxtPort.Text, out int port))
            {
                MessageBox.Show("Введите корректный порт.", "Ошибка", MessageBoxButton.OK, MessageBoxImage.Warning);
                return;
            }

            BtnConnect.IsEnabled = false;
            LstMessages.Items.Clear();
            LstUsers.Items.Clear();

            try
            {
                await _client.ConnectAsync(TxtIp.Text.Trim(), port, TxtUsername.Text.Trim());

                BtnDisconnect.IsEnabled = true;
                TxtIp.IsEnabled = false;
                TxtPort.IsEnabled = false;
                TxtUsername.IsEnabled = false;
            }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "Ошибка подключения", MessageBoxButton.OK, MessageBoxImage.Error);
                BtnConnect.IsEnabled = true;
                BtnDisconnect.IsEnabled = false;
            }
        }

        private async void BtnDisconnect_Click(object sender, RoutedEventArgs e)
        {
            BtnDisconnect.IsEnabled = false;
            await _client.DisconnectAsync();
        }

        private async System.Threading.Tasks.Task SendMessageAsync()
        {
            if (string.IsNullOrWhiteSpace(TxtMessage.Text)) return;

            try
            {
                await _client.SendMessageAsync(TxtMessage.Text.Trim());
                TxtMessage.Clear();
            }
            catch (Exception ex)
            {
                LstMessages.Items.Add($"[{DateTime.Now:HH:mm:ss}] ОШИБКА: {ex.Message}");
            }
        }

        protected override async void OnClosing(CancelEventArgs e)
        {
            if (!_isClosing && _client != null)
            {
                e.Cancel = true;
                _isClosing = true;

                try
                {
                    await _client.DisconnectAsync();
                }
                catch
                {

                }

                Close();
            }

            base.OnClosing(e);
        }
    }
}