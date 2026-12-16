using System;
using UnityEngine;

namespace Shift.Core
{
    public enum Festival : byte
    {
        None = 0,
        Pongal = 1,
        Diwali = 2,
    }

    /// <summary>
    /// Date-based festival windows. Pure and deterministic, so the same date always gives the same
    /// festival on every device (it's cosmetic, so devices near midnight may briefly differ).
    /// Pongal runs from Bhogi to Kaanum Pongal (13–17 January). Diwali follows the lunar calendar,
    /// so its main day comes from a table; the window is three days before to two days after.
    /// </summary>
    public static class SeasonalCalendar
    {
        // Lakshmi Puja (main Diwali day) by year.
        private static readonly (int Year, int Month, int Day)[] DiwaliDays =
        {
            (2025, 10, 20), (2026, 11, 8), (2027, 10, 29), (2028, 10, 17), (2029, 11, 5),
            (2030, 10, 26), (2031, 11, 14), (2032, 11, 2),
        };

        public const int DiwaliDaysBefore = 3;
        public const int DiwaliDaysAfter = 2;

        public static Festival Active(DateTime date)
        {
            date = date.Date;
            if (date.Month == 1 && date.Day >= 13 && date.Day <= 17) return Festival.Pongal;
            if (TryGetDiwali(date.Year, out var day) && date >= day.AddDays(-DiwaliDaysBefore) && date <= day.AddDays(DiwaliDaysAfter))
                return Festival.Diwali;
            return Festival.None;
        }

        public static bool TryGetDiwali(int year, out DateTime day)
        {
            foreach (var d in DiwaliDays)
                if (d.Year == year) { day = new DateTime(d.Year, d.Month, d.Day); return true; }
            day = default;
            return false;
        }

        /// <summary>First and last day of a festival's window in a year (false if unknown for that year).</summary>
        public static bool TryGetWindow(Festival f, int year, out DateTime first, out DateTime last)
        {
            first = last = default;
            switch (f)
            {
                case Festival.Pongal:
                    first = new DateTime(year, 1, 13);
                    last = new DateTime(year, 1, 17);
                    return true;
                case Festival.Diwali:
                    if (!TryGetDiwali(year, out var day)) return false;
                    first = day.AddDays(-DiwaliDaysBefore);
                    last = day.AddDays(DiwaliDaysAfter);
                    return true;
                default:
                    return false;
            }
        }

        public static string Name(Festival f) => f == Festival.Pongal ? "Pongal" : f == Festival.Diwali ? "Diwali" : string.Empty;

        public static string Greeting(Festival f) =>
            f == Festival.Pongal ? "Happy Pongal!" : f == Festival.Diwali ? "Happy Diwali!" : string.Empty;
    }

    /// <summary>
    /// The festival theme in use: today's festival, unless the player turned decorations off in
    /// Settings. <c>-shiftFestival=diwali|pongal</c> on the command line forces one (screenshots, tests).
    /// </summary>
    public static class SeasonalTheme
    {
        private const string EnabledKey = "shift.festival.enabled";
        private static Festival? _override;
        private static bool _argsRead;

        public static bool Enabled
        {
            get => PlayerPrefs.GetInt(EnabledKey, 1) == 1;
            set { PlayerPrefs.SetInt(EnabledKey, value ? 1 : 0); PlayerPrefs.Save(); }
        }

        /// <summary>Today's festival, whether or not decorations are on (gifts can still be claimed).</summary>
        public static Festival Today
        {
            get
            {
                ReadArgs();
                return _override ?? SeasonalCalendar.Active(DateTime.Now);
            }
        }

        /// <summary>The festival to decorate for: today's, if decorations are enabled.</summary>
        public static Festival Current => Enabled ? Today : Festival.None;

        /// <summary>Forces a festival (null = follow the date). For tests and screenshots.</summary>
        public static void SetOverride(Festival? f)
        {
            _argsRead = true;
            _override = f;
        }

        private static void ReadArgs()
        {
            if (_argsRead) return;
            _argsRead = true;
            foreach (var a in Environment.GetCommandLineArgs())
            {
                if (!a.StartsWith("-shiftFestival=", StringComparison.OrdinalIgnoreCase)) continue;
                string v = a.Substring("-shiftFestival=".Length).ToLowerInvariant();
                _override = v == "diwali" ? Festival.Diwali : v == "pongal" ? Festival.Pongal : Festival.None;
            }
        }
    }
}
