using CryoSector.Data;
using CryoSector.Logic;
using Godot;

public partial class Main
{
    Control profile = null!;
    OptionButton names = null!;
    LineEdit username = null!, password = null!;
    Label info = null!;
    List<Profiles.Player> players = [];
    bool creating, deleting;
    T Field<T>(string name) where T : Control => profile.GetNode<T>("Card/" + name);
    static Profiles Store => Profiles.Local;

    void SetupProfiles()
    {
        profile = GetNode<Control>("ProfileWindow");
        names = Field<OptionButton>("Names");
        username = Field<LineEdit>("Name");
        password = Field<LineEdit>("Password");
        info = Field<Label>("Info");
        BindModal(profile, CloseProfiles);
        Bind("Layout/Profile", OpenProfiles);
        Bind("ProfileWindow/Card/Close", CloseProfiles);
        Bind("ProfileWindow/Card/Login", () => Mode(false));
        Bind("ProfileWindow/Card/Create", () => Mode(true));
        Bind("ProfileWindow/Card/Logout", () => { Store.Logout(); UpdatePlayer(); OpenProfiles(); });
        Bind("ProfileWindow/Card/Submit", Submit);
        Bind("ProfileWindow/Card/Delete", () =>
        {
            if (deleting) { Mode(false); return; }
            deleting = true;
            names.Disabled = true;
            Field<Button>("Delete").Text = "Отмена";
            Field<Button>("Submit").Text = "Удалить навсегда";
            Field<Button>("Submit").ThemeTypeVariation = "ExitButton";
            Field<Button>("Delete").ThemeTypeVariation = "";
            info.Text = "Будут удалены профиль, исследования и все результаты. Для подтверждения введите пароль.";
            password.Clear();
            password.GrabFocus();
        });
        names.ItemSelected += _ => { password.Clear(); info.Text = ""; password.GrabFocus(); };
        username.TextSubmitted += _ => password.GrabFocus();
        password.TextSubmitted += _ => { if (!deleting) Submit(); };
        UpdatePlayer();
    }

    void UpdatePlayer()
    {
        GetNode<Button>("Layout/Play").Disabled = GetNode<Button>("Layout/Continue").Disabled = Store.Active == null;
        GetNode<Label>("Layout/PlayerName").Text = Store.Active?.Name ?? "Войдите в профиль";
        GetNode<Label>("Layout/Record").Text = Store.Progress is { } s
            ? $"Сектор 1 · {Store.Mode.Title()} · {(s.Completed ? "Пройден" : "Доступен")}\nПопытки {s.Attempts}   Рекорд {s.Best}"
            : "Для игры нужен профиль";
        Field<Button>("Logout").Visible = Store.Active != null;
    }

    void CloseProfiles()
    {
        password.Clear();
        profile.Hide();
        GetNode<Button>(Store.Active == null ? "Layout/Profile" : "Layout/Play").GrabFocus();
    }

    void OpenProfiles()
    {
        profile.Show();
        names.Clear();
        players.Clear();
        username.Clear();
        try
        {
            players = Store.List();
            foreach (var p in players) names.AddItem(p.Name);
            if (players.Count > 0) names.Select(Math.Max(0, players.FindIndex(p => p.Id == Store.Active?.Id)));
            Mode(players.Count == 0);
        }
        catch (ProfileException e)
        {
            Mode(false);
            ShowError(e);
        }
    }

    void Mode(bool create)
    {
        creating = create;
        deleting = false;
        names.Disabled = false;
        names.Visible = !create;
        username.Visible = create;
        Field<Button>("Login").ButtonPressed = !create;
        Field<Button>("Create").ButtonPressed = create;
        Field<Button>("Delete").Visible = !create && players.Count > 0;
        Field<Button>("Delete").Text = "Удалить";
        Field<Button>("Delete").ThemeTypeVariation = "ExitButton";
        Field<Button>("Submit").ThemeTypeVariation = "";
        Field<Button>("Submit").Text = create ? "Создать" : "Войти";
        Field<Button>("Submit").Disabled = !create && players.Count == 0;
        info.Text = create ? "Выберите уникальное имя и пароль." :
            players.Count == 0 ? "Профилей пока нет. Выберите «Создать новый»." : "";
        password.Clear();
        (create ? username : password).GrabFocus();
    }

    void ShowError(ProfileException e)
    {
        if (e.InnerException != null) GD.PushWarning(e.ToString());
        info.Text = e.Message;
        password.Clear();
    }

    void Submit()
    {
        if (!profile.Visible || Field<Button>("Submit").Disabled) return;
        try
        {
            if (creating) Store.Create(username.Text, password.Text);
            else if (names.Selected >= 0) Store.Authenticate(players[names.Selected].Id, password.Text, deleting);
            else return;
            UpdatePlayer();
            if (deleting) { OpenProfiles(); info.Text = "Профиль удалён."; }
            else CloseProfiles();
        }
        catch (ProfileException e) { ShowError(e); }
    }
}
