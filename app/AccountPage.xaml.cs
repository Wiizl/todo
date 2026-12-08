using System.Globalization;
using TodoLists.Controls;
using TodoLists.Services;

namespace TodoLists;

/// <summary>Log in / create account, back up and restore.</summary>
public partial class AccountPage : ContentPage
{
    bool _registerMode;

    public AccountPage()
    {
        InitializeComponent();
    }

    static object Res(string key) => Application.Current!.Resources[key];

    protected override void OnAppearing()
    {
        base.OnAppearing();
        CloudSync.StateChanged += Refresh;
        Refresh();
    }

    protected override void OnDisappearing()
    {
        CloudSync.StateChanged -= Refresh;
        base.OnDisappearing();
    }

    protected override bool OnBackButtonPressed()
    {
        if (Dialog.IsOpen) { Dialog.Cancel(); return true; }
        return base.OnBackButtonPressed();
    }

    void Refresh()
    {
        LoggedOutPanel.IsVisible = !CloudSync.IsLoggedIn;
        LoggedInPanel.IsVisible = CloudSync.IsLoggedIn;

        if (!CloudSync.IsLoggedIn)
        {
            if (CloudSync.LastError != null) ShowError(ErrorLabel, CloudSync.LastError);
            return;
        }

        UserLabel.Text = $"Logged in as {CloudSync.Username}";
        var last = CloudSync.LastBackup is { } t ? t.ToString("d MMM, HH:mm", CultureInfo.InvariantCulture) : null;
        StatusLabel.Text = CloudSync.State switch
        {
            SyncState.Uploading => "Backing up…",
            SyncState.Offline => "Offline. Changes will be backed up later.",
            SyncState.Conflict => "⚠️ The backup was changed from another phone. Choose below which data to keep.",
            SyncState.Error => $"⚠️ {CloudSync.LastError}",
            _ => last == null ? "Not backed up yet" : $"Last backup: {last}",
        };
        BackupButton.Text = CloudSync.State == SyncState.Conflict ? "Keep this phone's data" : "Back up now";
    }

    // ---------------- logged out ----------------

    void OnModeClicked(object? sender, EventArgs e)
    {
        _registerMode = !_registerMode;
        InvitePanel.IsVisible = _registerMode;
        ConfirmPanel.IsVisible = _registerMode;
        ConfirmPasswordEntry.Text = "";
        LoginButton.Text = _registerMode ? "Create account" : "Log in";
        ModeButton.Text = _registerMode ? "I already have an account" : "Create a new account";
        ErrorLabel.IsVisible = false;
    }

    async void OnLoginClicked(object? sender, EventArgs e)
    {
        var user = UsernameEntry.Text?.Trim() ?? "";
        var pass = PasswordEntry.Text ?? "";
        if (user.Length < 3) { ShowError(ErrorLabel, "Enter your username."); return; }
        if (pass.Length < 8) { ShowError(ErrorLabel, "The password has at least 8 characters."); return; }
        if (_registerMode && pass != (ConfirmPasswordEntry.Text ?? ""))
        { ShowError(ErrorLabel, "The passwords don't match. Type the same password in both fields."); return; }

        KeyboardHelper.Hide();
        string? error;
        using (BusyScope())
            error = _registerMode
                ? await CloudSync.RegisterAsync(user, pass, InviteEntry.Text?.Trim() ?? "")
                : await CloudSync.LoginAsync(user, pass);
        if (error != null) { ShowError(ErrorLabel, error); return; }

        PasswordEntry.Text = ConfirmPasswordEntry.Text = InviteEntry.Text = "";
        ErrorLabel.IsVisible = false;
        Refresh();
        await AfterLoginAsync();
    }

    /// <summary>New phone with no data -> restore. Data on both sides -> ask. Nothing on the server -> first backup.</summary>
    async Task AfterLoginAsync()
    {
        bool? hasBackup;
        using (BusyScope()) hasBackup = await CloudSync.HasBackupAsync();

        if (hasBackup == false) { await CloudSync.UploadAsync(); return; }
        if (hasBackup == null) { await Dialog.AlertAsync("Can't reach the server", "Logged in, but the backup could not be checked. Try again later."); return; }

        if (Store.IsEmpty) { await RestoreAndReloadAsync(); return; }
        await AskWhichDataAsync("Backup found",
            "This account already has a backup, and this phone has lists too. Which one do you want to keep?");
    }

    async Task AskWhichDataAsync(string title, string message)
    {
        var choice = await Dialog.ActionsAsync(title, message, "☁️", new List<DialogAction>
        {
            new("Use the backup (replace this phone's data)"),
            new("Keep this phone's data (replace the backup)", Destructive: true),
        }, "Decide later");

        if (choice == 0) await RestoreAndReloadAsync();
        else if (choice == 1) using (BusyScope()) await CloudSync.UploadAsync(overwrite: true);
    }

    // ---------------- logged in ----------------

    async void OnBackupClicked(object? sender, EventArgs e)
    {
        if (CloudSync.State == SyncState.Conflict)
        {
            if (!await Dialog.ConfirmAsync("Replace the backup?",
                    "The backup will be replaced with what is on this phone. Changes made on the other phone will be lost.", "Replace"))
                return;
            using (BusyScope()) await CloudSync.UploadAsync(overwrite: true);
            return;
        }
        using (BusyScope()) await CloudSync.UploadAsync();
    }

    async void OnRestoreClicked(object? sender, EventArgs e)
    {
        if (!Store.IsEmpty && !await Dialog.ConfirmAsync("Restore from backup?",
                "Everything on this phone will be replaced with the backup.", "Restore"))
            return;
        await RestoreAndReloadAsync();
    }

    async Task RestoreAndReloadAsync()
    {
        string? error;
        using (BusyScope()) error = await CloudSync.RestoreAsync();
        if (error != null) { await Dialog.AlertAsync("Restore failed", error); return; }

        // the lists are new objects now: rebuild the tabs so every page shows them
        var window = Application.Current?.Windows.FirstOrDefault();
        if (window != null) window.Page = new MainTabs();
    }

    void OnChangePasswordClicked(object? sender, EventArgs e)
    {
        PasswordPanel.IsVisible = !PasswordPanel.IsVisible;
        PasswordErrorLabel.IsVisible = false;
    }

    async void OnSavePasswordClicked(object? sender, EventArgs e)
    {
        var current = CurrentPasswordEntry.Text ?? "";
        var next = NewPasswordEntry.Text ?? "";
        if (next.Length < 8) { ShowError(PasswordErrorLabel, "The new password needs at least 8 characters."); return; }
        if (next != (ConfirmNewPasswordEntry.Text ?? ""))
        { ShowError(PasswordErrorLabel, "The new passwords don't match. Type the same password in both fields."); return; }

        KeyboardHelper.Hide();
        string? error;
        using (BusyScope()) error = await CloudSync.ChangePasswordAsync(current, next);
        if (error != null) { ShowError(PasswordErrorLabel, error); return; }

        CurrentPasswordEntry.Text = NewPasswordEntry.Text = ConfirmNewPasswordEntry.Text = "";
        PasswordPanel.IsVisible = false;
        await Dialog.AlertAsync("Password changed", "Other phones using this account will need to log in again.");
    }

    async void OnLogoutClicked(object? sender, EventArgs e)
    {
        if (!await Dialog.ConfirmAsync("Log out?",
                "Your lists stay on this phone, but changes will no longer be backed up.", "Log out"))
            return;
        CloudSync.Logout();
        Refresh();
    }

    // ---------------- helpers ----------------

    IDisposable BusyScope()
    {
        Busy.IsVisible = Busy.IsRunning = true;
        IsEnabledAll(false);
        return new Scope(() => { Busy.IsVisible = Busy.IsRunning = false; IsEnabledAll(true); });
    }

    void IsEnabledAll(bool enabled)
    {
        LoggedOutPanel.IsEnabled = enabled;
        LoggedInPanel.IsEnabled = enabled;
    }

    sealed class Scope(Action onDispose) : IDisposable
    {
        public void Dispose() => onDispose();
    }

    static void ShowError(Label label, string text)
    {
        label.Text = text;
        label.IsVisible = true;
    }

    void OnBackgroundTapped(object? sender, TappedEventArgs e)
    {
        foreach (var entry in new[] { UsernameEntry, PasswordEntry, ConfirmPasswordEntry, InviteEntry, CurrentPasswordEntry, NewPasswordEntry, ConfirmNewPasswordEntry })
            entry.Unfocus();
        KeyboardHelper.Hide();
    }

    void OnFieldFocused(object? sender, FocusEventArgs e)
    {
        if ((sender as VisualElement)?.Parent is Border b)
            b.Stroke = new SolidColorBrush((Color)Res("Primary"));
    }

    void OnFieldUnfocused(object? sender, FocusEventArgs e)
    {
        if ((sender as VisualElement)?.Parent is Border b)
            b.Stroke = Colors.Transparent;
    }
}
