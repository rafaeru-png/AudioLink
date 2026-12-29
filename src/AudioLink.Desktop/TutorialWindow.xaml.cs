using System.Windows;
using System.Windows.Media;

namespace AudioLink.Desktop;

public partial class TutorialWindow : Window
{
    private int _step;

    public TutorialWindow()
    {
        InitializeComponent();
        ShowStep(0);
    }

    private void BackButton_Click(object sender, RoutedEventArgs e)
    {
        if (_step > 0)
        {
            ShowStep(_step - 1);
        }
    }

    private void NextButton_Click(object sender, RoutedEventArgs e)
    {
        if (_step < 3)
        {
            ShowStep(_step + 1);
        }
        else
        {
            Close();
        }
    }

    private void SkipButton_Click(object sender, RoutedEventArgs e) => Close();

    private void ShowStep(int step)
    {
        _step = Math.Clamp(step, 0, 3);
        StepOnePanel.Visibility = _step == 0 ? Visibility.Visible : Visibility.Collapsed;
        StepTwoPanel.Visibility = _step == 1 ? Visibility.Visible : Visibility.Collapsed;
        StepThreePanel.Visibility = _step == 2 ? Visibility.Visible : Visibility.Collapsed;
        StepFourPanel.Visibility = _step == 3 ? Visibility.Visible : Visibility.Collapsed;

        var active = new SolidColorBrush(Color.FromRgb(45, 131, 255));
        var inactive = new SolidColorBrush(Color.FromRgb(37, 58, 92));
        StepOneDot.Background = _step >= 0 ? active : inactive;
        StepTwoDot.Background = _step >= 1 ? active : inactive;
        StepThreeDot.Background = _step >= 2 ? active : inactive;
        StepFourDot.Background = _step >= 3 ? active : inactive;
        BackButton.IsEnabled = _step > 0;
        NextButton.Content = _step == 3 ? "Concluir" : "Próximo";
    }
}
