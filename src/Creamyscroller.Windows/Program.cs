// SPDX-License-Identifier: GPL-3.0-or-later
// Copyright (C) 2026 Renan Leitão

namespace Creamyscroller;

internal static class Program
{
    [STAThread]
    private static void Main(string[] args)
    {
        using var mutex = new Mutex(true, @"Local\Creamyscroller.SingleInstance", out var firstInstance);
        using var showSignal = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Creamyscroller.ShowSettings");

        if (!firstInstance)
        {
            // Already running: ask that instance to show its window (unless we were started silently).
            if (!args.Contains("--background")) showSignal.Set();
            return;
        }

        Application.ThreadException += (_, e) => Log.Write("Erro na interface: " + e.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, e) => Log.Write("Erro fatal: " + e.ExceptionObject);

        ApplicationConfiguration.Initialize();
        Application.SetColorMode(SystemColorMode.System);

        var openSettings = !args.Contains("--background");
        Application.Run(new TrayApp(showSignal, openSettings));
    }
}
