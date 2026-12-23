using Godot;

public partial class Main
{
    void CheckProfileMenu()
    {
        var play = GetNode<Button>("Layout/Play");
        var resume = GetNode<Button>("Layout/Continue");
        if (!play.Disabled || !resume.Disabled) throw new InvalidOperationException("Anonymous play");
        OpenProfiles();
        username.Text = "Пилот";
        password.Text = "test";
        Submit();
        if (play.Disabled || resume.Disabled || profile.Visible || Store.Active == null || password.Text != "")
            throw new InvalidOperationException("Profile creation failed");
        OpenProfiles();
        Field<Button>("Logout").EmitSignal(BaseButton.SignalName.Pressed);
        password.Text = "wrong";
        Submit();
        if (!play.Disabled || !resume.Disabled || Store.Active != null || !profile.Visible)
            throw new InvalidOperationException("Incorrect password accepted");
        password.Text = "test";
        Submit();
        if (play.Disabled || resume.Disabled || profile.Visible)
            throw new InvalidOperationException("Cannot sign in");
        GD.Print("GODOT_PROFILES_OK");
    }
}
