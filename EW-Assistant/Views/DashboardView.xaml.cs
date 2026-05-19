using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

namespace EW_Assistant
{
    public partial class DashboardView : UserControl
    {
        public DashboardView()
        {
            InitializeComponent();
            Loaded += DashboardView_Loaded;
            Unloaded += DashboardView_Unloaded;
        }

        private void DashboardView_Loaded(object sender, RoutedEventArgs e)
        {
            SubscribeInfoItemsAutoScroll();
            ScrollInfoListToLast();
        }

        private void DashboardView_Unloaded(object sender, RoutedEventArgs e)
        {
            UnsubscribeInfoItemsAutoScroll();
        }

        private void SubscribeInfoItemsAutoScroll()
        {
            var window = ResolveMainWindow();
            if (window == null)
                return;

            window.InfoItems.CollectionChanged -= InfoItems_CollectionChanged;
            window.InfoItems.CollectionChanged += InfoItems_CollectionChanged;
        }

        private void UnsubscribeInfoItemsAutoScroll()
        {
            var window = ResolveMainWindow();
            if (window == null)
                return;

            window.InfoItems.CollectionChanged -= InfoItems_CollectionChanged;
        }

        private void InfoItems_CollectionChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            _ = Dispatcher.BeginInvoke(new Action(ScrollInfoListToLast), DispatcherPriority.Background);
        }

        private void ScrollInfoListToLast()
        {
            var window = ResolveMainWindow();
            if (window == null || InfoList == null || window.InfoItems.Count == 0)
                return;

            InfoList.ScrollIntoView(window.InfoItems[window.InfoItems.Count - 1]);
        }

        private void BtnClearInfo_Click(object sender, RoutedEventArgs e)
        {
            var window = ResolveMainWindow();
            if (window == null)
                return;

            window.InfoItems.Clear();
            SetMainWindowStatus("已清空 AI 运行信息");
        }

        private void BtnCopyInfo_Click(object sender, RoutedEventArgs e)
        {
            CopySelectedInfoItems();
        }

        private void BtnCopyAllInfo_Click(object sender, RoutedEventArgs e)
        {
            var window = ResolveMainWindow();
            if (window == null)
                return;

            CopyInfoItems(window.InfoItems, "已复制全部 AI 运行信息");
        }

        private void InfoList_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.C && (Keyboard.Modifiers & ModifierKeys.Control) == ModifierKeys.Control)
            {
                CopySelectedInfoItems();
                e.Handled = true;
            }
        }

        private void CopySelectedInfoItems()
        {
            var selected = InfoList == null
                ? new List<ProgramInfoItem>()
                : InfoList.SelectedItems.Cast<ProgramInfoItem>().ToList();

            if (selected.Count == 0 && InfoList?.SelectedItem is ProgramInfoItem item)
            {
                selected.Add(item);
            }

            CopyInfoItems(selected, $"已复制 {selected.Count} 条 AI 运行信息");
        }

        private void CopyInfoItems(IEnumerable<ProgramInfoItem> items, string successText)
        {
            var list = items == null
                ? new List<ProgramInfoItem>()
                : items.Where(x => x != null).ToList();

            if (list.Count == 0)
            {
                SetMainWindowStatus("没有可复制的 AI 运行信息");
                return;
            }

            try
            {
                Clipboard.SetText(BuildInfoClipboardText(list), TextDataFormat.UnicodeText);
                SetMainWindowStatus(successText);
            }
            catch (Exception ex)
            {
                SetMainWindowStatus("复制失败：" + ex.Message);
            }
        }

        private static string BuildInfoClipboardText(IEnumerable<ProgramInfoItem> items)
        {
            var sb = new StringBuilder();
            foreach (var item in items)
            {
                if (item == null)
                    continue;

                if (sb.Length > 0)
                    sb.AppendLine();

                sb.Append('[')
                  .Append(item.Time.ToString("yyyy-MM-dd HH:mm:ss"))
                  .Append("] ")
                  .Append(item.Text ?? string.Empty);
            }

            return sb.ToString();
        }

        private static void SetMainWindowStatus(string text)
        {
            var window = ResolveMainWindow();
            if (window != null)
                window.StatusText = text ?? string.Empty;
        }

        private static MainWindow ResolveMainWindow()
        {
            if (MainWindow.Instance != null)
                return MainWindow.Instance;

            return Application.Current?.Windows.OfType<MainWindow>().FirstOrDefault();
        }
    }
}
