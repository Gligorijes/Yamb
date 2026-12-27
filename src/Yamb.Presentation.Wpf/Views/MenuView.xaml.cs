using System.Windows.Controls;

namespace Yamb.Presentation.Wpf.Views;

public partial class MenuView : UserControl
{
    public MenuView(
        bool hasSavedGame,
        Action onNewGame,
        Action onResume,
        Action onSettings,
        Action onLeaderboard,
        Action onHelp,
        Action onTutorial,
        Action onAchievements,
        Action onExit)
    {
        InitializeComponent();

        ResumeButton.IsEnabled = hasSavedGame;
        ResumeSubtitle.Text = Localization.Text(
            hasSavedGame ? "L.Menu.ResumeSubtitle" : "L.Menu.NoSaved");

        NewGameButton.Click += (_, _) => onNewGame();
        TutorialButton.Click += (_, _) => onTutorial();
        AchievementsButton.Click += (_, _) => onAchievements();
        ResumeButton.Click += (_, _) => onResume();
        SettingsButton.Click += (_, _) => onSettings();
        LeaderboardButton.Click += (_, _) => onLeaderboard();
        HelpButton.Click += (_, _) => onHelp();
        ExitButton.Click += (_, _) => onExit();
    }
}
