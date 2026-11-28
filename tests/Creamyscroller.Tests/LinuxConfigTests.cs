// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

using Creamyscroller.Linux;

namespace Creamyscroller.Tests;

public class LinuxConfigTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "creamy-tests-" + Guid.NewGuid().ToString("N"));
    private string File => Path.Combine(_dir, "config.json");

    [Fact]
    public void Missing_file_gives_macos_defaults()
    {
        var c = new ConfigStore(File).Current;
        Assert.True(c.Enabled);
        Assert.Equal(Easing.EaseOutQuint, c.Profile.Easing);
        Assert.True(c.LibinputCompensation);
    }

    [Fact]
    public void Set_edits_nested_values_case_insensitively()
    {
        var store = new ConfigStore(File);
        store.Set("profile.animationTimeMs", "450");
        store.Set("Profile.ReverseVertical", "true");
        store.Set("fastKey", "MouseSide");
        var c = store.Load();
        Assert.Equal(450, c.Profile.AnimationTimeMs);
        Assert.True(c.Profile.ReverseVertical);
        Assert.Equal(SpeedKey.MouseSide, c.FastKey);
    }

    [Fact]
    public void Set_rejects_unknown_keys()
    {
        var store = new ConfigStore(File);
        Assert.Throws<ArgumentException>(() => store.Set("profile.nope", "1"));
    }

    [Fact]
    public void Hand_edited_json_with_comments_and_strings_is_accepted()
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File, """
            {
              // comentário
              "enabled": false,
              "frameRate": "144",
              "profile": { "easing": "Linear", },
            }
            """);
        var c = new ConfigStore(File).Current;
        Assert.False(c.Enabled);
        Assert.Equal(144, c.FrameRate);
        Assert.Equal(Easing.Linear, c.Profile.Easing);
    }

    [Fact]
    public void Broken_file_is_backed_up_not_lost()
    {
        Directory.CreateDirectory(_dir);
        System.IO.File.WriteAllText(File, "{ isto não é json");
        var c = new ConfigStore(File).Current;
        Assert.True(c.Enabled);
        Assert.Single(Directory.GetFiles(_dir, "config.json.invalido-*"));
    }

    [Theory]
    [InlineData("Logitech G502", true)]
    [InlineData("Razer Viper", false)]
    public void Device_filters_match_name_substrings(string name, bool wanted)
    {
        var c = new LinuxConfig { IncludeDevices = { "logitech", "razer" }, ExcludeDevices = { "viper" } };
        Assert.Equal(wanted, c.WantsDevice(name));
    }

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, true);
    }
}
