using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace RssDesktop;

partial class MainWindow
{
    // --- Feed management page ---

    List<FeedRow> _manageRows = [];
    List<FeedRow> ManageSelection => ManageList.SelectedItems?.OfType<FeedRow>().ToList() ?? [];

    async void OnOpenManage(object? sender, RoutedEventArgs e)
    {
        if (_api == null) { Status.Text = "먼저 연결하세요."; return; }
        await Run(LoadManage);
        MainGrid.IsVisible = false;
        ManagePage.IsVisible = true;
    }

    async void OnCloseManage(object? sender, RoutedEventArgs e)
    {
        ManagePage.IsVisible = false;
        MainGrid.IsVisible = true;
        await Run(async () =>
        {
            await LoadFeeds();
            await LoadEntries(reset: true);
        });
    }

    async Task LoadManage()
    {
        var feeds = await _api!.Feeds();
        _manageRows = [.. feeds.OrderBy(f => f.Category, StringComparer.OrdinalIgnoreCase)
            .ThenBy(f => f.Title, StringComparer.OrdinalIgnoreCase)
            .Select(f => new FeedRow(f, f.Title == "" ? f.Url : f.Title))];
        FilterManage();
    }

    void FilterManage()
    {
        var q = (ManageSearch.Text ?? "").Trim();
        var rows = _manageRows.Where(r => r.Matches(q)).ToList();
        ManageList.ItemsSource = rows;
        var errors = _manageRows.Count(r => r.HasError);
        ManageCount.Text = $"{rows.Count} / {_manageRows.Count}개" + (errors > 0 ? $" · 오류 {errors}개" : "");
    }

    void OnManageSearch(object? sender, TextChangedEventArgs e) => FilterManage();

    void OnManageSelection(object? sender, SelectionChangedEventArgs e)
    {
        var rows = ManageSelection;
        ManageDeleteText.Text = rows.Count == 0 ? "삭제할 피드를 먼저 고르세요." : $"피드 {rows.Count}개와 그 글을 모두 삭제할까요? 되돌릴 수 없습니다.";
        if (rows.Count > 0) ManageGroupBox.Text = rows[0].Feed.Category;
    }

    async void OnManageCopy(object? sender, RoutedEventArgs e)
    {
        var urls = ManageSelection.Select(r => r.Url).ToList();
        if (Clipboard is { } cb && urls.Count > 0)
            await Run(() => cb.SetTextAsync(string.Join(Environment.NewLine, urls)), $"링크 {urls.Count}개를 복사했습니다.");
    }

    async void OnManageRefresh(object? sender, RoutedEventArgs e)
    {
        var rows = ManageSelection;
        if (_api == null || rows.Count == 0) return;
        await Run(async () =>
        {
            await Task.WhenAll(rows.Select(r => _api.RefreshFeed(r.Feed.Id)));
            await LoadManage();
        }, $"{rows.Count}개를 새로 가져왔습니다.");
    }

    async void OnManageSetGroup(object? sender, RoutedEventArgs e)
    {
        var rows = ManageSelection;
        ManageGroupButton.Flyout?.Hide();
        if (_api == null || rows.Count == 0) return;
        var group = ManageGroupBox.Text ?? "";
        await Run(async () =>
        {
            foreach (var r in rows) await _api.SetCategory(r.Feed.Id, group);
            await LoadManage();
        }, $"{rows.Count}개의 그룹을 바꿨습니다.");
    }

    async void OnManageDelete(object? sender, RoutedEventArgs e)
    {
        var rows = ManageSelection;
        ManageDeleteButton.Flyout?.Hide();
        if (_api == null || rows.Count == 0) return;
        await Run(async () =>
        {
            foreach (var r in rows) await _api.DeleteFeed(r.Feed.Id);
            await LoadManage();
        }, $"{rows.Count}개를 삭제했습니다.");
    }

    async void OnAddFeed(object? sender, RoutedEventArgs e)
    {
        var url = (NewFeedBox.Text ?? "").Trim();
        if (_api == null || url == "") return;
        await Run(async () =>
        {
            var fd = await _api.AddFeed(url);
            NewFeedBox.Text = "";
            SubscribeButton.Flyout?.Hide();
            await LoadFeeds();
            await LoadEntries(reset: true);
            if (fd.Error != "") throw new ApiException("구독했지만 가져오지 못했습니다: " + fd.Error);
        }, "구독했습니다.");
    }
}
