using System;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Arena.App.ViewModels;

namespace Arena.App;

public sealed class ViewLocator : IDataTemplate
{
    public Control? Build(object? data)
    {
        if (data is null)
        {
            return null;
        }

        var viewName = data.GetType().FullName!.Replace("ViewModel", "View", StringComparison.Ordinal);
        var viewType = Type.GetType(viewName);

        return viewType is not null
            ? (Control)Activator.CreateInstance(viewType)!
            : new TextBlock { Text = $"View not found: {viewName}" };
    }

    public bool Match(object? data)
    {
        return data is ViewModelBase;
    }
}