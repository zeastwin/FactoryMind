using System.Windows;
using System.Windows.Controls;

namespace EW_Assistant.Views
{
    public partial class BoardHubView : UserControl
    {
        private ProductionBoardView _productionView;
        private AlarmView _alarmView;

        public BoardHubView()
        {
            InitializeComponent();
            Loaded += BoardHubView_Loaded;
        }

        private void BoardHubView_Loaded(object sender, RoutedEventArgs e)
        {
            if (BoardContentHost?.Content == null)
                ShowProductionBoard();
        }

        private void ProductionTab_Checked(object sender, RoutedEventArgs e)
        {
            ShowProductionBoard();
        }

        private void AlarmTab_Checked(object sender, RoutedEventArgs e)
        {
            ShowAlarmBoard();
        }

        private void ShowProductionBoard()
        {
            if (BoardContentHost == null)
                return;

            if (_productionView == null)
                _productionView = new ProductionBoardView();

            if (!ReferenceEquals(BoardContentHost.Content, _productionView))
                BoardContentHost.Content = _productionView;
        }

        private void ShowAlarmBoard()
        {
            if (BoardContentHost == null)
                return;

            if (_alarmView == null)
                _alarmView = new AlarmView();

            if (!ReferenceEquals(BoardContentHost.Content, _alarmView))
                BoardContentHost.Content = _alarmView;
        }
    }
}
