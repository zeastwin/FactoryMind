using System;
using System.IO;
using System.Windows;
using System.Windows.Media.Imaging;

namespace EW_Assistant.Views.Processes
{
    public partial class ProcessImagePreviewWindow : Window
    {
        public string ImagePath { get; }

        public string ImageFileName { get; }

        public BitmapImage ImageSource { get; }

        public ProcessImagePreviewWindow(string imagePath)
        {
            ImagePath = imagePath ?? string.Empty;
            ImageFileName = Path.GetFileName(ImagePath);
            ImageSource = LoadImage(ImagePath);

            InitializeComponent();
            DataContext = this;
        }

        private static BitmapImage LoadImage(string path)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.UriSource = new Uri(path, UriKind.Absolute);
            image.EndInit();
            image.Freeze();
            return image;
        }

        private void CloseButton_Click(object sender, RoutedEventArgs e)
        {
            Close();
        }

    }
}
