// Copyright (c) 2019-2026 Chris Pulman and contributors. All rights reserved.
// Chris Pulman and contributors licenses this file to you under the MIT license.
// See the LICENSE file in the project root for full license information.

namespace VeyloraRx;

/// <summary>Child controls reserved for the file browser, below the dock range.</summary>
internal enum FilePart
{
    /// <summary>Hidden inspector.</summary>
    None = 0,

    /// <summary>Menu command for creating an empty colour bitmap.</summary>
    NewBitmap = 222,

    /// <summary>Menu and keyboard command outside the toolbar control range.</summary>
    Preview = 223,

    /// <summary>Back control.</summary>
    Back = 224,

    /// <summary>Forward control.</summary>
    Forward = 225,

    /// <summary>Up control.</summary>
    Up = 226,

    /// <summary>Refresh control.</summary>
    Refresh = 227,

    /// <summary>Address control.</summary>
    Address = 228,

    /// <summary>New control.</summary>
    New = 229,

    /// <summary>Create an empty text document.</summary>
    NewText = 230,

    /// <summary>Compress the selected items into a new ZIP archive.</summary>
    Zip = 231,

    /// <summary>Choose an app for the selected file.</summary>
    OpenWith = 232,

    /// <summary>Cut control.</summary>
    Cut = 233,

    /// <summary>Copy control.</summary>
    Copy = 234,

    /// <summary>Copy selected paths to the Windows clipboard.</summary>
    CopyPath = 235,

    /// <summary>Paste control.</summary>
    Paste = 236,

    /// <summary>Rename control.</summary>
    Rename = 237,

    /// <summary>Invert selection in the displayed rows.</summary>
    Invert = 238,

    /// <summary>View control.</summary>
    View = 239,

    /// <summary>Show check boxes for row selection.</summary>
    Checks = 240,

    /// <summary>Open selected folders in tabs.</summary>
    FolderTabs = 241,

    /// <summary>Open selected folders in an independent window.</summary>
    FolderWindow = 242,

    /// <summary>Actions control.</summary>
    Actions = 243,

    /// <summary>Details control.</summary>
    Details = 244,

    /// <summary>Windows control.</summary>
    Windows = 245,

    /// <summary>Native properties for the selected item.</summary>
    Properties = 246,

    /// <summary>Home control.</summary>
    Home = 247,

    /// <summary>Desktop control.</summary>
    Desktop = 248,

    /// <summary>Documents control.</summary>
    Documents = 249,

    /// <summary>Downloads control.</summary>
    Downloads = 250,

    /// <summary>Pictures control.</summary>
    Pictures = 251,

    /// <summary>Music control.</summary>
    Music = 252,

    /// <summary>Videos control.</summary>
    Videos = 253,

    /// <summary>Computer control.</summary>
    Computer = 254,

    /// <summary>Drives control.</summary>
    Drives = 255,

    /// <summary>Name control.</summary>
    Name = 256,

    /// <summary>Modified control.</summary>
    Modified = 257,

    /// <summary>Type control.</summary>
    Type = 258,

    /// <summary>Size control.</summary>
    Size = 259,

    /// <summary>New Tab control.</summary>
    NewTab = 260,

    /// <summary>Close Tab control.</summary>
    CloseTab = 261,

    /// <summary>Tab 1 control.</summary>
    Tab1 = 262,

    /// <summary>Tab 2 control.</summary>
    Tab2 = 263,

    /// <summary>Tab 3 control.</summary>
    Tab3 = 264,

    /// <summary>Tab 4 control.</summary>
    Tab4 = 265,

    /// <summary>Tab 5 control.</summary>
    Tab5 = 266,

    /// <summary>Tab 6 control.</summary>
    Tab6 = 267,

    /// <summary>Tab 7 control.</summary>
    Tab7 = 268,

    /// <summary>Tab 8 control.</summary>
    Tab8 = 269,

    /// <summary>Windows network browser.</summary>
    Network = 270,

    /// <summary>Windows Recycle Bin.</summary>
    RecycleBin = 271,

    /// <summary>First OneDrive shortcut.</summary>
    Cloud1 = 272,

    /// <summary>Second OneDrive shortcut.</summary>
    Cloud2 = 273,

    /// <summary>Third OneDrive shortcut.</summary>
    Cloud3 = 274,

    /// <summary>Fourth OneDrive shortcut.</summary>
    Cloud4 = 275,

    /// <summary>End control.</summary>
    End = 276,
}
