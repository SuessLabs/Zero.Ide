// Copyright Xeno Innovations, Inc. 2026
// See the LICENSE file in the project root for more information.

using System;
using System.Linq;
using System.Threading.Tasks;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Zero.Ide.Themes;

namespace Zero.Ide.Tests;

[TestClass]
public class ToolbarIconTests
{
  [TestMethod]
  public Task FileGlyphsUseTheActiveForegroundAt16PixelsAsync() => HeadlessTest.RunAsync(() =>
    {
      string[] keys = ["IconProjectGrid", "IconProjectLayers", "IconProjectPackage", "IconSourceBraces", "IconSourceFunction"];
      var icons = new StackPanel();
      var window = new Window { Content = icons };
      window.Resources.MergedDictionaries.Add(new ResourceInclude(new Uri("avares://Zero.Ide/"))
      {
        Source = new Uri("avares://Zero.Ide/Themes/ToolbarIcons.axaml"),
      });

      Assert.IsTrue(window.Resources.TryGetResource("FileGlyphIconTemplate", null, out var template));
      Assert.IsInstanceOfType<IDataTemplate>(template);

      foreach (var key in keys)
      {
        Assert.IsTrue(window.Resources.TryGetResource(key, null, out var geometry), key);
        Assert.IsInstanceOfType<StreamGeometry>(geometry);
        icons.Children.Add(new ContentControl { Content = geometry, ContentTemplate = (IDataTemplate)template });
      }

      try
      {
        window.Show();
        var themeResources = IdeThemes.CreateResources();
        foreach (var variant in new[] { ThemeVariant.Light, ThemeVariant.Dark, IdeThemes.CoolSlateVariant })
        {
          window.RequestedThemeVariant = variant;
          Dispatcher.UIThread.RunJobs();
          window.UpdateLayout();

          Assert.IsTrue(themeResources.TryGetResource("IdeTextBrush", variant, out var foreground));
          Assert.IsInstanceOfType<ISolidColorBrush>(foreground);

          var paths = icons.GetVisualDescendants().OfType<Path>().ToArray();
          Assert.HasCount(keys.Length, paths);

          foreach (var path in paths)
          {
            Assert.IsNotNull(path.Data);
            Assert.AreEqual(new Size(16, 16), path.Bounds.Size);
            Assert.AreSame(path.Data, path.RenderedGeometry);
            Assert.IsNull(path.Fill);
            Assert.AreEqual(1.5, path.StrokeThickness);
            Assert.AreEqual(PenLineCap.Round, path.StrokeLineCap);
            Assert.AreEqual(PenLineJoin.Round, path.StrokeJoin);
            Assert.IsInstanceOfType<ISolidColorBrush>(path.Stroke);
            Assert.AreEqual(((ISolidColorBrush)foreground).Color, ((ISolidColorBrush)path.Stroke).Color);
          }
        }
      }
      finally
      {
        window.Close();
      }
    });
}
