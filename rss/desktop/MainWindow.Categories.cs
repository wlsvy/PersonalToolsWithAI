using Avalonia.Controls;
using Avalonia.Interactivity;

namespace RssDesktop;

/// The entry list's side pane: loaded entries grouped by TF-IDF (Categorizer), with weights edited in a popup.
partial class MainWindow
{
#if DESK
    // desk links these sources but has its own MainWindow.axaml without the category pane.
    double ListWidth => 420;
    void InitCategories() { }
    void RefreshCategories() { }
#else
    const double CategoryPaneWidth = 340;

    void InitCategories() => CategoryToggle.IsChecked = _settings.Categorize;

    bool CategoriesOn => CategoryToggle.IsChecked == true;
    CategoryWeights Weights => _settings.Weights ?? new();
    double ListWidth => 420 + (CategoriesOn ? CategoryPaneWidth : 0);

    void OnCategoryToggled(object? sender, RoutedEventArgs e)
    {
        var on = CategoriesOn;
        CategorySplitter.IsVisible = CategoryPane.IsVisible = on;
        ListSplit.ColumnDefinitions[1].Width = on ? GridLength.Auto : new GridLength(0);
        ListSplit.ColumnDefinitions[2].Width = on ? new GridLength(CategoryPaneWidth) : new GridLength(0);
        // Grid mode's list already fills the reader's space; otherwise widen the column so the list keeps its width.
        // Width (not ActualWidth): this also runs from the constructor, before layout.
        if (!GridMode && MainGrid.ColumnDefinitions[2].Width is { IsAbsolute: true, Value: var w })
            MainGrid.ColumnDefinitions[2].Width = new GridLength(Math.Max(420, w + (on ? CategoryPaneWidth : -CategoryPaneWidth)));
        if (_settings.Categorize != on)
        {
            _settings = _settings with { Categorize = on };
            SaveSettings();
        }
        RefreshCategories();
    }

    void RefreshCategories() => CategoryList.ItemsSource = CategoriesOn ? Categorizer.Group([.. _entries], Weights) : null;

    void OnCategoryEntryClicked(object? sender, RoutedEventArgs e)
    {
        if ((sender as Button)?.DataContext is not EntryItem item) return;
        EntryList.SelectedItem = item;
        EntryList.ScrollIntoView(item);
    }

    void OnWeightsOpening(object? sender, EventArgs e) => FillWeights(Weights);

    void FillWeights(CategoryWeights w)
    {
        WTitle.Value = (decimal)w.Title;
        WBody.Value = (decimal)w.Body;
        WFeed.Value = (decimal)w.Feed;
        WClusters.Value = w.Clusters;
        WMinDf.Value = w.MinDf;
        WBoosts.Text = w.Boosts;
    }

    void OnWeightsReset(object? sender, RoutedEventArgs e) => FillWeights(new());

    void OnWeightsApply(object? sender, RoutedEventArgs e)
    {
        _settings = _settings with
        {
            Weights = new((double)(WTitle.Value ?? 0), (double)(WBody.Value ?? 0), (double)(WFeed.Value ?? 0),
                (int)(WClusters.Value ?? 0), (int)(WMinDf.Value ?? 1), WBoosts.Text ?? ""),
        };
        SaveSettings();
        RefreshCategories();
        WeightsButton.Flyout?.Hide();
    }
#endif
}
