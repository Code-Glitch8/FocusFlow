namespace FocusFlow.Desktop.Converters;

using System;
using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;

public class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
        {
            var inverted = parameter?.ToString()?.ToLower() == "inverse";
            if (inverted) boolValue = !boolValue;
            return boolValue ? Visibility.Visible : Visibility.Collapsed;
        }
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is Visibility visibility)
        {
            var inverted = parameter?.ToString()?.ToLower() == "inverse";
            var result = visibility == Visibility.Visible;
            return inverted ? !result : result;
        }
        return false;
    }
}

public class BoolToAccentBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue && boolValue)
        {
            return Application.Current?.FindResource("PrimaryHueMidBrush") ?? Brushes.Indigo;
        }
        return Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class StringToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string str && !string.IsNullOrEmpty(str))
        {
            var inverted = parameter?.ToString()?.ToLower() == "inverse";
            return inverted ? Visibility.Collapsed : Visibility.Visible;
        }
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class IntToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is int intValue)
        {
            var inverted = parameter?.ToString()?.ToLower() == "inverse";
            var result = intValue > 0;
            return inverted ? !result : result ? Visibility.Visible : Visibility.Collapsed;
        }
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class SessionStatusToStringConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string status)
        {
            return status switch
            {
                "ACTIVE" => "Focusing...",
                "PAUSED" => "Paused",
                "ON_BREAK" => "On Break",
                "COMPLETED" => "Completed",
                _ => "Ready"
            };
        }
        return "Ready";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class TimeSpanToStringConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is TimeSpan ts)
        {
            return ts.ToString(@"hh\:mm\:ss");
        }
        if (value is int seconds)
        {
            return TimeSpan.FromSeconds(seconds).ToString(@"mm\:ss");
        }
        return "00:00";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class ProgressToAngleConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is double progress)
        {
            return (progress / 100.0) * 360.0;
        }
        return 0.0;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class PriorityToColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string priority)
        {
            return priority switch
            {
                "High" => Application.Current?.FindResource("MaterialDesignValidationErrorBrush") ?? Brushes.Red,
                "Medium" => new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)),
                "Low" => Application.Current?.FindResource("MaterialDesignSuccessBrush") ?? Brushes.Green,
                _ => Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray
            };
        }
        return Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class DifficultyToColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string difficulty)
        {
            return difficulty switch
            {
                "Easy" => Application.Current?.FindResource("MaterialDesignSuccessBrush") ?? Brushes.Green,
                "Medium" => new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)),
                "Hard" => Application.Current?.FindResource("MaterialDesignValidationErrorBrush") ?? Brushes.Red,
                _ => Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray
            };
        }
        return Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class NullToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        var inverted = parameter?.ToString()?.ToLower() == "inverse";
        var hasValue = value != null;
        return (inverted ? !hasValue : hasValue) ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class EnumToBooleanConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value == null || parameter == null) return false;
        return value.Equals(parameter);
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue && boolValue && parameter != null)
        {
            return parameter;
        }
        return Binding.DoNothing;
    }
}

public class BoolToAlignmentConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
        {
            var parts = parameter?.ToString()?.Split('|');
            if (parts != null && parts.Length == 2)
            {
                return boolValue
                    ? (HorizontalAlignment)Enum.Parse(typeof(HorizontalAlignment), parts[0])
                    : (HorizontalAlignment)Enum.Parse(typeof(HorizontalAlignment), parts[1]);
            }
        }
        return HorizontalAlignment.Left;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BoolToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
        {
            var parts = parameter?.ToString()?.Split('|');
            if (parts != null && parts.Length == 2)
            {
                var brushName = boolValue ? parts[0] : parts[1];
                if (brushName.StartsWith("{DynamicResource"))
                {
                    var resourceKey = brushName.Replace("{DynamicResource ", "").Replace("}", "").Trim();
                    return Application.Current?.FindResource(resourceKey) ?? Brushes.Transparent;
                }
                return new SolidColorBrush((Color)ColorConverter.ConvertFromString(brushName));
            }
        }
        return Brushes.Transparent;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BoolToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
        {
            var parts = parameter?.ToString()?.Split('|');
            if (parts != null && parts.Length == 2)
            {
                return boolValue ? parts[0] : parts[1];
            }
        }
        return "";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BoolToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
        {
            var parts = parameter?.ToString()?.Split('|');
            if (parts != null && parts.Length == 2)
            {
                return boolValue ? parts[0] : parts[1];
            }
        }
        return "";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BoolToColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is bool boolValue)
        {
            var parts = parameter?.ToString()?.Split('|');
            if (parts != null && parts.Length == 2)
            {
                var colorStr = boolValue ? parts[0] : parts[1];
                return new SolidColorBrush((Color)ColorConverter.ConvertFromString(colorStr));
            }
        }
        return Brushes.Transparent;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BlockModeToColorConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string mode)
        {
            return mode switch
            {
                "Strict" => new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F)),
                "Balanced" => new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)),
                "Lenient" => new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50)),
                _ => Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray
            };
        }
        return Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BlockTypeToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string type)
        {
            return type switch
            {
                "Process" => new SolidColorBrush(Color.FromRgb(0x19, 0x76, 0xD2)),
                "WindowTitle" => new SolidColorBrush(Color.FromRgb(0x9C, 0x27, 0xB0)),
                "Domain" => new SolidColorBrush(Color.FromRgb(0x00, 0x96, 0x88)),
                "UrlPattern" => new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)),
                "IpAddress" => new SolidColorBrush(Color.FromRgb(0x60, 0x7D, 0x8B)),
                _ => Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray
            };
        }
        return Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BlockTypeToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string type)
        {
            return type switch
            {
                "Process" => "Application",
                "WindowTitle" => "WindowRestore",
                "Domain" => "Web",
                "UrlPattern" => "Magnify",
                "IpAddress" => "IpNetwork",
                _ => "HelpCircle"
            };
        }
        return "HelpCircle";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BlockActionToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string action)
        {
            return action switch
            {
                "Block" => new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F)),
                "Warn" => new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)),
                "Allow" => new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50)),
                _ => Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray
            };
        }
        return Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BackupTypeToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string type)
        {
            return type switch
            {
                "Full" => new SolidColorBrush(Color.FromRgb(0x19, 0x76, 0xD2)),
                "Incremental" => new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50)),
                "Differential" => new SolidColorBrush(Color.FromRgb(0x9C, 0x27, 0xB0)),
                "Settings" => new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)),
                _ => Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray
            };
        }
        return Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BackupTypeToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string type)
        {
            return type switch
            {
                "Full" => "BackupRestore",
                "Incremental" => "ContentSaveOutline",
                "Differential" => "Sync",
                "Settings" => "Cog",
                _ => "BackupRestore"
            };
        }
        return "BackupRestore";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BackupStatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string status)
        {
            return status switch
            {
                "Completed" => new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50)),
                "InProgress" => new SolidColorBrush(Color.FromRgb(0x19, 0x76, 0xD2)),
                "Failed" => new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F)),
                "Pending" => new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)),
                _ => Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray
            };
        }
        return Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BackupStatusToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string status)
        {
            return status == "InProgress" ? Visibility.Visible : Visibility.Collapsed;
        }
        return Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BackupStatusToBoolConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string status)
        {
            return status == "Completed";
        }
        return false;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class BytesToStringConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is long bytes)
        {
            string[] suffixes = { "B", "KB", "MB", "GB", "TB" };
            int i = 0;
            double dblBytes = bytes;
            while (dblBytes >= 1024 && i < suffixes.Length - 1)
            {
                dblBytes /= 1024;
                i++;
            }
            return $"{dblBytes:F1} {suffixes[i]}";
        }
        return "0 B";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class SyncStatusToBrushConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string status)
        {
            return status switch
            {
                "Synced" => new SolidColorBrush(Color.FromRgb(0x4C, 0xAF, 0x50)),
                "Syncing" => new SolidColorBrush(Color.FromRgb(0x19, 0x76, 0xD2)),
                "Pending" => new SolidColorBrush(Color.FromRgb(0xFF, 0x98, 0x00)),
                "Conflict" => new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F)),
                "Error" => new SolidColorBrush(Color.FromRgb(0xD3, 0x2F, 0x2F)),
                "Offline" => new SolidColorBrush(Color.FromRgb(0x75, 0x75, 0x75)),
                _ => Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray
            };
        }
        return Application.Current?.FindResource("MaterialDesignBody") ?? Brushes.Gray;
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class SyncStatusToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string status)
        {
            return status switch
            {
                "Synced" => "CloudCheck",
                "Syncing" => "SyncCircle",
                "Pending" => "ClockAlert",
                "Conflict" => "AlertCircle",
                "Error" => "AlertCircle",
                "Offline" => "CloudOff",
                _ => "Cloud"
            };
        }
        return "Cloud";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class OperationToIconConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string operation)
        {
            return operation switch
            {
                "Creating Backup" => "BackupRestore",
                "Restoring Backup" => "BackupRestore",
                "Uploading to Cloud" => "CloudUpload",
                "Downloading from Cloud" => "CloudDownload",
                "Verifying Integrity" => "ShieldCheck",
                "Compressing" => "FileBox",
                "Encrypting" => "Lock",
                _ => "BackupRestore"
            };
        }
        return "BackupRestore";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}

public class OperationToTextConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
    {
        if (value is string operation)
        {
            return operation switch
            {
                "Creating Backup" => "Creating Backup...",
                "Restoring Backup" => "Restoring Backup...",
                "Uploading to Cloud" => "Uploading to Cloud...",
                "Downloading from Cloud" => "Downloading from Cloud...",
                "Verifying Integrity" => "Verifying Integrity...",
                "Compressing" => "Compressing Data...",
                "Encrypting" => "Encrypting Backup...",
                _ => "Processing..."
            };
        }
        return "Processing...";
    }

    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
    {
        throw new NotImplementedException();
    }
}