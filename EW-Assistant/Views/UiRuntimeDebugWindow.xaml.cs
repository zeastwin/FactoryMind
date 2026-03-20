using System.Windows;

namespace EW_Assistant.Views
{
    /// <summary>
    /// 多轮任务流调试输出独立窗体。
    /// </summary>
    public partial class UiRuntimeDebugWindow : Window
    {
        public UiRuntimeDebugWindow(Window owner, object dataContext)
        {
            InitializeComponent();
            Owner = owner;
            DataContext = dataContext;
        }
    }
}
