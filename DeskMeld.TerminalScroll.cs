using System;
using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using Microsoft.Terminal.Wpf;

internal sealed class TerminalScrollStyle : IDisposable
{
    private readonly ScrollBar bar;
    private readonly DependencyPropertyDescriptor maximum;
    private bool hasReportedRange;
    public double Maximum { get { return hasReportedRange ? bar.Maximum : 0; } }
    public bool IsVisible { get { return bar.Visibility == Visibility.Visible; } }

    public TerminalScrollStyle(TerminalControl terminal)
    {
        bar = terminal.FindName("scrollbar") as ScrollBar;
        if (bar == null) throw new InvalidOperationException("Terminal scrollbar was not found in the pinned terminal component.");

        bar.Width = 8;
        bar.Focusable = false;
        bar.Background = Brushes.Transparent;
        bar.BorderBrush = Brushes.Transparent;
        bar.BorderThickness = new Thickness(0);
        bar.Visibility = Visibility.Collapsed;
        bar.Loaded += StyleNativeParts;

        maximum = DependencyPropertyDescriptor.FromProperty(RangeBase.MaximumProperty, typeof(ScrollBar));
        maximum.AddValueChanged(bar, OnMaximumChanged);
        UpdateVisibility(bar, EventArgs.Empty);
    }

    private void OnMaximumChanged(object sender, EventArgs args)
    {
        hasReportedRange = true;
        UpdateVisibility(sender, args);
    }

    private void UpdateVisibility(object sender, EventArgs args)
    {
        bar.Visibility = hasReportedRange && bar.Maximum > bar.Minimum ? Visibility.Visible : Visibility.Collapsed;
    }

    private void StyleNativeParts(object sender, RoutedEventArgs args)
    {
        bar.ApplyTemplate();
        var track = bar.Template.FindName("PART_Track", bar) as Track;
        if (track == null) return;

        track.Thumb.Template = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type Thumb}'>
 <Border x:Name='Handle' Width='2' HorizontalAlignment='Center' Background='#A0A0A0' CornerRadius='1'/>
 <ControlTemplate.Triggers>
  <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Handle' Property='Background' Value='#D0D0D0'/><Setter TargetName='Handle' Property='Width' Value='6'/></Trigger>
  <Trigger Property='IsDragging' Value='True'><Setter TargetName='Handle' Property='Background' Value='#E0E0E0'/><Setter TargetName='Handle' Property='Width' Value='6'/></Trigger>
 </ControlTemplate.Triggers>
</ControlTemplate>");

        var transparentButton = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='{x:Type RepeatButton}'>
 <Border Background='#0C0C0C'/>
</ControlTemplate>");
        RestyleButtons(bar, transparentButton);
    }

    private static void RestyleButtons(DependencyObject parent, ControlTemplate template)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            var button = child as RepeatButton;
            if (button != null) button.Template = template;
            else RestyleButtons(child, template);
        }
    }

    public void Dispose()
    {
        bar.Loaded -= StyleNativeParts;
        if (maximum != null) maximum.RemoveValueChanged(bar, OnMaximumChanged);
    }
}
