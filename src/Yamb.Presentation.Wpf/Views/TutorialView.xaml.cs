using System.Windows;
using System.Windows.Controls;

namespace Yamb.Presentation.Wpf.Views;

public partial class TutorialView : UserControl
{
    private static readonly string[] PageKeys =
    [
        "1", "2", "3", "4", "5", "6"
    ];

    private readonly Action _onBack;
    private int _index;

    public TutorialView(Action onBack)
    {
        InitializeComponent();
        _onBack = onBack;
        Render();
    }

    private void Render()
    {
        string number = PageKeys[_index];
        StepBadge.Text = number;
        PageTitle.Text = Localization.Text($"L.Tutorial.Page{number}Title");
        PageText.Text = Localization.Text($"L.Tutorial.Page{number}Text");
        StepText.Text = Localization.Format("L.Tutorial.StepOf", _index + 1, PageKeys.Length);
        BackButton.IsEnabled = _index > 0;
        bool last = _index == PageKeys.Length - 1;
        NextButton.Content = Localization.Text(last ? "L.Tutorial.Finish" : "L.Tutorial.Next");
    }

    private void OnBackClick(object sender, RoutedEventArgs e)
    {
        if (_index <= 0) return;
        _index--;
        Render();
    }

    private void OnNextClick(object sender, RoutedEventArgs e)
    {
        if (_index < PageKeys.Length - 1)
        {
            _index++;
            Render();
            return;
        }

        Complete();
    }

    private void OnSkipClick(object sender, RoutedEventArgs e) => Complete();

    private void Complete()
    {
        _onBack();
    }
}
