using System;
using System.Windows;
using ChatClient.Interfaces;
using ChatClient.Services;

namespace ChatClient
{
    public partial class MainWindow : Window
    {
        private IChatClient _client;

        public MainWindow()
        {
            InitializeComponent();
            _client = new MockChatClient();

            _client.OnMessageReceived += (msg) => Dispatcher.Invoke(() => LstMessages.Items.Add(msg));
            _client.OnUserListUpdated += (users) => Dispatcher.Invoke(() => {
                LstUsers.Items.Clear();
                foreach (var u in users) LstUsers.Items.Add(u);
            });

            BtnConnect.Click += async (s, e) => {
                await _client.ConnectAsync(TxtIp.Text, int.Parse(TxtPort.Text), TxtUsername.Text);
                BtnConnect.IsEnabled = false; BtnDisconnect.IsEnabled = true;
            };

            BtnDisconnect.Click += async (s, e) => {
                await _client.DisconnectAsync();
                BtnConnect.IsEnabled = true; BtnDisconnect.IsEnabled = false;
            };

            BtnSend.Click += async (s, e) => await SendMessage();

            TxtMessage.KeyDown += async (s, e) => {
                if (e.Key == System.Windows.Input.Key.Enter) await SendMessage();
            };
        }

        private async System.Threading.Tasks.Task SendMessage()
        {
            if (string.IsNullOrWhiteSpace(TxtMessage.Text)) return;
            string msg = $"{TxtUsername.Text}: {TxtMessage.Text}";
            await _client.SendMessageAsync(msg);
            TxtMessage.Clear();
        }
    }
}
