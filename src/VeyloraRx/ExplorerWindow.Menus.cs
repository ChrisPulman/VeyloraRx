// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

using VeyloraRx.Shelf;
using static VeyloraRx.NativeMethods;

namespace VeyloraRx;

/// <summary>Holds private return codes outside the native toolbar range.</summary>
internal sealed partial class Desktop
{
    /// <summary>Show metadata columns.</summary>
    internal const int ViewDetails = 8;

    /// <summary>Reduce row spacing.</summary>
    internal const int ViewCompact = 9;

    /// <summary>Show paths alongside columns.</summary>
    internal const int ViewContent = 10;

    /// <summary>Show names only.</summary>
    internal const int ViewList = 11;

    /// <summary>Show names with a subtitle.</summary>
    internal const int ViewTiles = 12;

    /// <summary>Show a grid of small icons.</summary>
    internal const int ViewSmallIcons = 46;

    /// <summary>Show a grid of medium icons.</summary>
    internal const int ViewMediumIcons = 47;

    /// <summary>Show a grid of large icons.</summary>
    internal const int ViewLargeIcons = 48;

    /// <summary>Show a grid of extra-large icons.</summary>
    internal const int ViewExtraLargeIcons = 49;

    /// <summary>Order from low to high.</summary>
    internal const int SortAscending = 13;

    /// <summary>Order from high to low.</summary>
    internal const int SortDescending = 14;

    /// <summary>Toggle file suffixes for common document and media types.</summary>
    internal const int ViewExtensions = 15;

    /// <summary>Toggle the places rail independently of the details pane.</summary>
    internal const int ViewNavigation = 16;

    /// <summary>Toggle cached previews in the owning file list.</summary>
    internal const int ViewThumbnails = 39;

    /// <summary>First command in the folder filter menu.</summary>
    internal const int FilterStart = 17;

    /// <summary>Thumbnail choice shared by both menu layouts.</summary>
    private const string ThumbnailLabel = "Show thu&mbnails";

    /// <summary>Search expressions shared by menu construction and dispatch.</summary>
    private static readonly (string Label, string Query)[] Filters =
    [
        ("Clear search", string.Empty),
        ("Pinned", "attr:pinned"),
        ("Unpinned", "attr:unpinned"),
        ("Offline", "attr:offline"),
        ("Read-only", "attr:readonly"),
        ("Archive", "attr:archive"),
        ("Compressed", "attr:compressed"),
        ("Encrypted", "attr:encrypted"),
        ("Reparse point", "attr:reparse"),
        ("Hidden", "attr:hidden"),
        ("System", "attr:system"),
    ];

    /// <summary>Attaches a child to the root menu or releases it immediately on failure.</summary>
    /// <param name="parent">Menu that owns all attached children until tracking ends.</param>
    /// <param name="child">Newly allocated popup or zero.</param>
    /// <param name="label">Accessible submenu label.</param>
    /// <returns>Attached popup or zero.</returns>
    internal static nint AttachSubmenu(nint parent, nint child, string label)
    {
        const uint Popup = 0x10;
        if (child == 0)
        {
            return 0;
        }

        if (AppendMenu(parent, Popup, (nuint)child, label) == 0)
        {
            _ = DestroyMenu(child);
            return 0;
        }

        return child;
    }

    /// <summary>Adds one checked or unchecked choice.</summary>
    /// <param name="menu">Parent submenu.</param>
    /// <param name="id">Command number.</param>
    /// <param name="label">Menu text.</param>
    /// <param name="active">Whether this option is selected.</param>
    /// <param name="disabled">Whether the edit would exceed the query limit.</param>
    private static void Choice(nint menu, int id, string label, bool active, bool disabled = false)
    {
        const uint Checked = 8;
        _ = AppendMenu(menu, (active ? Checked : 0) | (disabled ? 1U : 0), (nuint)id, label);
    }

    /// <summary>Checks whether a popup command edits the search query.</summary>
    /// <param name="command">Selected native command.</param>
    /// <returns>Whether this is a filter command.</returns>
    private static bool IsFilter(int command) => (uint)(command - FilterStart) < (uint)Filters.Length;

    /// <summary>Clears the search or toggles one predicate in the current expression.</summary>
    /// <param name="query">Expression without a drive prefix.</param>
    /// <param name="command">Filter command.</param>
    /// <returns>Updated expression.</returns>
    private static string ChangeFilter(string query, int command) =>
        command == FilterStart ? string.Empty : AttributeFilter.Toggle(query, Filters[command - FilterStart].Query);

    /// <summary>Builds the attribute menu for a folder or published index results.</summary>
    /// <param name="parent">Popup receiving the submenu.</param>
    /// <param name="query">Current search text.</param>
    /// <param name="offset">Position after the optional drive prefix.</param>
    private void AppendFilters(nint parent, string query, int offset = 0)
    {
        var filter = AttachSubmenu(parent, CreateFileMenu(), "&Filter");
        if (filter == 0)
        {
            return;
        }

        for (var i = 0; i < Filters.Length; i++)
        {
            var option = Filters[i];
            var active = AttributeFilter.Contains(query, option.Query, offset);
            var disabled = i != 0 && !active && query.Length + 1 + option.Query.Length > InputLength;
            Choice(filter, FilterStart + i, option.Label, active, disabled);
        }
    }

    /// <summary>Builds the menu from the current window's presentation state.</summary>
    internal sealed partial class ExplorerWindow
    {
        /// <summary>Whether common file extensions are visible in this window.</summary>
        private bool _showExtensions = true;

        /// <summary>Whether the list and details pane use cached previews.</summary>
        private bool _thumbnails = true;

        /// <summary>Gets the number of additional folders that fit in this window.</summary>
        internal int FreeTabs => ExplorerTabs.TabLimit - _tabs.Count;

        /// <summary>Gets the actual direction, accounting for newest and largest first.</summary>
        private bool Descending => _reverse ^ (_order is FolderOrder.Modified or FolderOrder.Size);

        /// <summary>Gets the active column command.</summary>
        private FilePart SortColumn => _order switch
        {
            FolderOrder.Modified => FilePart.Modified,
            FolderOrder.Type => FilePart.Type,
            FolderOrder.Size => FilePart.Size,
            _ => FilePart.Name,
        };

        /// <summary>Adds checked presentation options to the existing cancellable popup.</summary>
        /// <param name="parent">Root menu.</param>
        internal void AppendPresentationMenus(nint parent)
        {
            var tabs = AttachSubmenu(parent, _host.CreateFileMenu(), "&Tabs");
            if (tabs != 0)
            {
                foreach (ref readonly var item in ExplorerTabBindings.Commands)
                {
                    var disabled = item.Command switch
                    {
                        ExplorerTabBindings.New or ExplorerTabBindings.Duplicate => FreeTabs == 0,
                        ExplorerTabBindings.MoveLeft => _tabs.Selected == 0,
                        ExplorerTabBindings.MoveRight => _tabs.Selected == _tabs.Count - 1,
                        ExplorerTabBindings.Reopen => !_tabs.CanReopen,
                        _ => _tabs.Count == 1,
                    };
                    Choice(tabs, item.Command, item.Menu, false, disabled);
                }

                Choice(tabs, ExplorerTabBindings.CloseRight, "Close tabs to the r&ight", false, _tabs.Selected == _tabs.Count - 1);
                Choice(tabs, ExplorerTabBindings.CloseOthers, "Close &other tabs", false, _tabs.Count == 1);
            }

            var view = AttachSubmenu(parent, _host.CreateFileMenu(), "&View");
            if (view != 0)
            {
                AppendViews(view);
            }

            if (_view.Directory.Length > 0 || _view.IsIndexed)
            {
                _host.AppendFilters(parent, _tabs.Filter);
            }

            if (_view.Directory.Length == 0)
            {
                return;
            }

            var sort = AttachSubmenu(parent, _host.CreateFileMenu(), "Sort &by");
            if (sort != 0)
            {
                AppendSort(sort);
            }
        }

        /// <summary>Offers all row layouts and independent visibility controls.</summary>
        /// <param name="menu">View submenu.</param>
        private void AppendViews(nint menu)
        {
            const uint Separator = 0x800;
            foreach (var item in ExplorerRows.MenuItems)
            {
                Choice(menu, item.Command, item.Menu, _rows == item);
            }

            _ = AppendMenu(menu, Separator, 0, string.Empty);
            Choice(menu, (int)FilePart.Checks, "&Item check boxes", _checks);
            Choice(menu, ViewNavigation, "Na&vigation pane", _navigation);
            Choice(menu, (int)FilePart.Details, $"Details &pane\tAlt+Shift+{ShortcutGuide.Details}", _pane == FilePart.Details);
            Choice(menu, (int)FilePart.Preview, $"Preview pa&ne\tAlt+{ShortcutGuide.Details}", _pane == FilePart.Preview);
            Choice(menu, ViewThumbnails, ThumbnailLabel, _thumbnails);
            Choice(menu, ViewExtensions, "File name &extensions", _showExtensions);
            Choice(menu, Exposure, "&Hidden items", _hidden);
        }

        /// <summary>Provides direct sorting even when column headers are not visible.</summary>
        /// <param name="menu">Sort submenu.</param>
        private void AppendSort(nint menu)
        {
            const uint Separator = 0x800;
            var column = SortColumn;
            Choice(menu, (int)FilePart.Name, "&Name", column == FilePart.Name);
            Choice(menu, (int)FilePart.Modified, "Date &modified", column == FilePart.Modified);
            Choice(menu, (int)FilePart.Type, "&Type", column == FilePart.Type);
            Choice(menu, (int)FilePart.Size, "&Size", column == FilePart.Size);
            _ = AppendMenu(menu, Separator, 0, string.Empty);
            Choice(menu, SortAscending, "&Ascending", !Descending);
            Choice(menu, SortDescending, "&Descending", Descending);
        }

        /// <summary>Changes direction only when the user selects the opposite order.</summary>
        /// <param name="descending">Requested direction.</param>
        private void SetSortDirection(bool descending)
        {
            if (descending != Descending)
            {
                Sort(SortColumn);
            }
        }

        /// <summary>Dispatches only commands revalidated by the root tracking loop.</summary>
        /// <param name="command">Enabled command.</param>
        private void ApplyPopupCommand(int command)
        {
            if (ExplorerRows.IsView(command))
            {
                SetView(ExplorerRows.FromCommand(command));
            }
            else if (command is SortAscending or SortDescending)
            {
                SetSortDirection(command == SortDescending);
            }
            else if (command == ViewNavigation)
            {
                _navigation = !_navigation;
                Resize();
            }
            else if (IsFilter(command))
            {
                _ = SetWindowText(_edit, ChangeFilter(_tabs.Filter, command));
            }
            else if (command == ViewThumbnails)
            {
                _thumbnails = !_thumbnails;
                _ = InvalidateRect(_list, 0, 0);
                _ = InvalidateRect(Window, 0, 0);
            }
            else if (command == ViewExtensions)
            {
                _showExtensions = !_showExtensions;
                _ = InvalidateRect(_list, 0, 0);
            }
            else if (command != (int)SortColumn)
            {
                Command(command, 0);
            }
        }
    }
}
