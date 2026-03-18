using System.Windows;

namespace EW_Assistant.Views
{
    /// <summary>
    /// UiRuntime 截图放大查看窗体。
    /// </summary>
    public partial class UiRuntimeImagePreviewWindow : Window
    {
        public UiRuntimeImagePreviewWindow(Window owner, object dataContext)
        {
            InitializeComponent();
            Owner = owner;
            DataContext = dataContext;
        }
    }
}
