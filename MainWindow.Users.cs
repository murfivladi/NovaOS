using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using NovaOS.Core;
using static NovaOS.Core.Ui;

namespace NovaOS;

/// <summary>Вход на экране блокировки, смена пользователя, ввод пароля.</summary>
public partial class MainWindow
{
    StackPanel _lockUsers;
    PasswordBox _lockPwd;
    Border _lockPwdHost;
    TextBlock _lockMsg, _lockHint;
    UserRecord _lockSel;
    TextBox _quickNote;

    UIElement BuildLockLogin()
    {
        _lockUsers = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
        _lockPwd = new PasswordBox { Width = 270, FontSize = 15 };
        _lockPwd.KeyDown += (s, e) =>
        {
            if (e.Key != Key.Enter) return;
            e.Handled = true;
            TryUnlock();
        };
        var go = Clickable(Ico("", 14, Theme.OnAccent), TryUnlock, new Thickness(13, 10, 13, 10), 10, Theme.Accent, null, "Войти");
        go.Margin = new Thickness(8, 0, 0, 0);
        _lockPwdHost = new Border
        {
            HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 18, 0, 0),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Children = { _lockPwd, go } }
        };
        _lockMsg = Txt("", 13, B(0xFF, 0x7A, 0x8F));
        _lockMsg.HorizontalAlignment = HorizontalAlignment.Center;
        _lockMsg.Margin = new Thickness(0, 10, 0, 0);
        _lockHint = Txt("", 13, Theme.Muted);
        _lockHint.HorizontalAlignment = HorizontalAlignment.Center;
        _lockHint.Margin = new Thickness(0, 8, 0, 0);
        _lockHint.BeginAnimation(OpacityProperty, new DoubleAnimation(1, .35, TimeSpan.FromSeconds(1.6)) { AutoReverse = true, RepeatBehavior = RepeatBehavior.Forever });
        return new StackPanel
        {
            VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(0, 0, 0, 70),
            Children = { _lockUsers, _lockPwdHost, _lockMsg, _lockHint }
        };
    }

    void PrepareLock()
    {
        _lockSel = Profiles.Current;
        _lockPwd.Password = "";
        _lockMsg.Text = "";
        RenderLockUsers();
    }

    void RenderLockUsers()
    {
        if (_lockUsers == null) return;
        _lockSel ??= Profiles.Current;
        _lockUsers.Children.Clear();
        foreach (var u in Profiles.Users)
        {
            bool sel = u == _lockSel;
            double size = sel ? 84 : 54;
            var c = Theme.Parse(u.Color);
            var avatar = new Grid { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center };
            avatar.Children.Add(new Border
            {
                CornerRadius = new CornerRadius(size / 2), BorderThickness = new Thickness(sel ? 2.5 : 1.5),
                BorderBrush = sel ? Brushes.White : B(255, 255, 255, 0x40),
                Background = new LinearGradientBrush(c, Color.FromRgb(0x7B, 0x2F, 0xF7), 45),
                Effect = sel ? new System.Windows.Media.Effects.DropShadowEffect { Color = c, BlurRadius = 34, ShadowDepth = 0, Opacity = .8 } : null,
                Child = new TextBlock
                {
                    Text = u.Initial, FontSize = sel ? 32 : 20, FontWeight = FontWeights.SemiBold, Foreground = Brushes.White,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center
                }
            });
            if (u.HasPassword)
                avatar.Children.Add(new Border
                {
                    Width = 22, Height = 22, CornerRadius = new CornerRadius(11), Background = B(0x0A, 0x0D, 0x18),
                    BorderBrush = Theme.Border, BorderThickness = new Thickness(1), Child = Ico("", 10, Theme.Text),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom
                });
            var name = Txt(u.Name, sel ? 20 : 13, sel ? Theme.Text : Theme.Muted, sel ? FontWeights.SemiBold : FontWeights.Normal);
            name.HorizontalAlignment = HorizontalAlignment.Center;
            name.Margin = new Thickness(0, 10, 0, 0);
            var item = new StackPanel { Margin = new Thickness(16, 0, 16, 0), VerticalAlignment = VerticalAlignment.Bottom, Background = Brushes.Transparent, Cursor = Cursors.Hand, Children = { avatar, name } };
            var user = u;
            item.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                if (_lockSel == user && !user.HasPassword) { TryUnlock(); return; }
                _lockSel = user;
                _lockPwd.Password = "";
                _lockMsg.Text = "";
                RenderLockUsers();
            };
            _lockUsers.Children.Add(item);
        }

        bool needPwd = _lockSel?.HasPassword == true;
        _lockPwdHost.Visibility = needPwd ? Visibility.Visible : Visibility.Collapsed;
        _lockHint.Text = needPwd ? "Введите пароль и нажмите Enter"
            : Profiles.Users.Count > 1 ? "Выберите пользователя (← →) и нажмите Enter" : "Нажмите любую клавишу или щёлкните, чтобы войти";
        if (needPwd && _lock?.Visibility == Visibility.Visible)
            Dispatcher.BeginInvoke(new Action(() => _lockPwd.Focus()), DispatcherPriority.Input);
    }

    /// <summary>Клавиши на экране блокировки. true — обработано.</summary>
    bool LockKey(KeyEventArgs e)
    {
        if (_booting || _unlocking) return true;
        var users = Profiles.Users;
        if ((e.Key == Key.Left || e.Key == Key.Right) && users.Count > 1 && !_lockPwd.IsKeyboardFocused)
        {
            int i = users.ToList().IndexOf(_lockSel ?? Profiles.Current);
            _lockSel = users[(i + (e.Key == Key.Right ? 1 : users.Count - 1)) % users.Count];
            _lockMsg.Text = "";
            RenderLockUsers();
            return true;
        }
        if ((_lockSel ?? Profiles.Current).HasPassword)
        {
            if (!_lockPwd.IsKeyboardFocused) _lockPwd.Focus();
            return false; // пусть символы уходят в поле пароля
        }
        TryUnlock();
        return true;
    }

    void Unlock() => TryUnlock();

    void TryUnlock()
    {
        if (_lock.Visibility != Visibility.Visible || _booting || _unlocking) return;
        var u = _lockSel ?? Profiles.Current;
        if (u.HasPassword && !Profiles.Verify(u, _lockPwd.Password))
        {
            bool empty = _lockPwd.Password.Length == 0;
            _lockMsg.Text = empty ? "Введите пароль" : "Неверный пароль";
            if (!empty)
            {
                Sound.Play("error");
                Shake(_lockPwdHost);
            }
            _lockPwd.Password = "";
            _lockPwd.Focus();
            return;
        }
        _lockPwd.Password = "";
        _lockMsg.Text = "";
        if (u != Profiles.Current) SwitchUser(u);
        UnlockAnimation();
    }

    static void Shake(UIElement el)
    {
        var tt = new TranslateTransform();
        el.RenderTransform = tt;
        var a = new DoubleAnimationUsingKeyFrames { Duration = TimeSpan.FromMilliseconds(420) };
        double[] xs = { 0, -14, 12, -9, 7, -4, 0 };
        for (int i = 0; i < xs.Length; i++)
            a.KeyFrames.Add(new LinearDoubleKeyFrame(xs[i], KeyTime.FromTimeSpan(TimeSpan.FromMilliseconds(i * 60))));
        tt.BeginAnimation(TranslateTransform.XProperty, a);
    }

    /// <summary>Переключиться на другого пользователя: его файлы, настройки и данные браузера.</summary>
    public void SwitchUser(UserRecord u)
    {
        WM.CloseAll();
        _notes.Clear();
        _unread = 0;
        Profiles.SetCurrent(u);
        Vfs.Load();
        Settings.Load();
        Settings.Current.User = u.Name;
        Apps.BrowserApp.ResetEnvironment();
        ApplySettings();
        RenderDesktopIcons();
        if (_quickNote != null) _quickNote.Text = Vfs.Read(QuickNotePath) ?? "";
        UpdateStatusCluster();
        _firstUnlock = true;
    }

    /// <summary>Диалог ввода пароля (символы скрыты).</summary>
    public async Task<string> AskPassword(string title, string label, bool confirm = false)
    {
        var p1 = new PasswordBox { Margin = new Thickness(0, 10, 0, 0) };
        PasswordBox p2 = confirm ? new PasswordBox { Margin = new Thickness(0, 8, 0, 0) } : null;
        void Keys(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Enter) { e.Handled = true; CloseDialog(1); }
            else if (e.Key == Key.Escape) { e.Handled = true; CloseDialog(0); }
        }
        p1.PreviewKeyDown += Keys;
        if (p2 != null) p2.PreviewKeyDown += Keys;
        p1.Loaded += (s, e) => p1.Focus();
        var body = new StackPanel { Children = { Para(label, 13.5), p1 } };
        if (p2 != null)
        {
            var again = Para("Повторите пароль:", 12.5);
            again.Margin = new Thickness(0, 12, 0, 0);
            body.Children.Add(again);
            body.Children.Add(p2);
        }
        int r = await Dialog(title, body, new[] { "Отмена", "OK" }, 1);
        if (r != 1) return null;
        if (p2 != null && p1.Password != p2.Password)
        {
            Notify("Пароли не совпадают", "Попробуйте ещё раз", "");
            return null;
        }
        return p1.Password;
    }
}
