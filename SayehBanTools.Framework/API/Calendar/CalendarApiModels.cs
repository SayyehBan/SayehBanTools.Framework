using System;
using System.Collections.Generic;

namespace SayehBanTools.Framework.API.Calendar
{
    /// <summary>
    /// محدوده مناسبت (کشوری، جهانی یا هر دو)
    /// </summary>
    public enum CalendarOccasionScope : byte
    {
        None = 0,
        National = 1,
        Global = 2,
        NationalAndGlobal = 3
    }

    /// <summary>
    /// نوع تعطیلی روز (غیرتعطیل، تعطیل معمولی هفتگی، تعطیل مراسمی/مناسبتی یا هر دو)
    /// </summary>
    public enum CalendarHolidayType : byte
    {
        None = 0,
        WeeklyRegular = 1,
        Ceremonial = 2,
        WeeklyAndCeremonial = 3
    }

    /// <summary>
    /// جزئیات یک مناسبت روز در پاسخ API تقویم
    /// </summary>
    public class CalendarOccasionItemDto
    {
        public int OccasionId { get; set; }
        public int CountryNameId { get; set; }
        public int MonthId { get; set; }
        public byte Day { get; set; }
        public string NationalOccasion { get; set; }
        public string GlobalOccasion { get; set; }
        public string OccasionDetails { get; set; }
        public bool IsCeremonialHoliday { get; set; }
        public byte OccasionScope { get; set; }
        public string OccasionScopeTitle { get; set; } = string.Empty;
        public byte HolidayType { get; set; }
        public string HolidayTypeTitle { get; set; } = string.Empty;
        public string LanguageCode { get; set; } = "fa";
        public string SourceLanguageCode { get; set; } = "fa";
        public bool IsTranslated { get; set; }
    }

    /// <summary>
    /// اطلاعات کامل یک روز تقویم (معادل time.ir) برحسب کد زبان و کشور
    /// </summary>
    public class CalendarDayInfoDto
    {
        public string LanguageCode { get; set; } = "fa";
        public int CountryNameId { get; set; }
        public string CalendarType { get; set; } = "Shahanshahi";
        public string TimeZoneId { get; set; } = "Asia/Tehran";
        public DateTime UtcNow { get; set; }
        public DateTime CountryLocalDateTime { get; set; }
        public string GregorianDate { get; set; } = string.Empty;
        public int GregorianYear { get; set; }
        public int GregorianMonth { get; set; }
        public int GregorianDay { get; set; }

        public int CalendarYear { get; set; }
        public int CalendarMonth { get; set; }
        public int CalendarDay { get; set; }
        public string FormattedDate { get; set; } = string.Empty;
        public string FormattedDateNativeDigits { get; set; } = string.Empty;
        public string ShahanshahiDate { get; set; } = string.Empty;
        public int ShahanshahiYear { get; set; }

        public byte WeekRow { get; set; }
        public string WeekName { get; set; } = string.Empty;
        public string WeekMeaning { get; set; }
        public int MonthRow { get; set; }
        public string MonthName { get; set; } = string.Empty;
        public string MonthMeaning { get; set; }

        public int DayOffWeekRow { get; set; }
        public bool IsWeeklyHoliday { get; set; }
        public bool IsCeremonialHoliday { get; set; }
        public bool IsHoliday { get; set; }
        public byte HolidayType { get; set; }
        public string HolidayTypeTitle { get; set; } = string.Empty;
        public byte OccasionScope { get; set; }
        public string OccasionScopeTitle { get; set; } = string.Empty;

        public string NationalOccasionSummary { get; set; }
        public string GlobalOccasionSummary { get; set; }
        public string BannerText { get; set; } = string.Empty;
        public string BannerTextNativeDigits { get; set; } = string.Empty;
        public List<CalendarOccasionItemDto> Occasions { get; set; } = new List<CalendarOccasionItemDto>();
    }

    /// <summary>
    /// پاسخ خلاصه تک‌خطی بنر تقویم روز با مناسبت
    /// </summary>
    public class CalendarDayBannerDto
    {
        public string LanguageCode { get; set; } = "fa";
        public int CountryNameId { get; set; }
        public string CalendarType { get; set; } = "Shahanshahi";
        public string FormattedDate { get; set; } = string.Empty;
        public string FormattedDateNativeDigits { get; set; } = string.Empty;
        public string NationalOccasion { get; set; }
        public string GlobalOccasion { get; set; }
        public bool IsWeeklyHoliday { get; set; }
        public bool IsCeremonialHoliday { get; set; }
        public bool IsHoliday { get; set; }
        public string HolidayTypeTitle { get; set; } = string.Empty;
        public string OccasionScopeTitle { get; set; } = string.Empty;
        public string BannerText { get; set; } = string.Empty;
        public string BannerTextNativeDigits { get; set; } = string.Empty;
        public DateTime UtcTimestamp { get; set; }
    }

    /// <summary>
    /// نمای ماهانه تقویم (مشابه نمای جدول ماهانه time.ir)
    /// </summary>
    public class CalendarMonthViewDto
    {
        public string LanguageCode { get; set; } = "fa";
        public int CountryNameId { get; set; }
        public string CalendarType { get; set; } = "Shahanshahi";
        public int Year { get; set; }
        public int Month { get; set; }
        public string MonthName { get; set; } = string.Empty;
        public string MonthMeaning { get; set; }
        public int DaysInMonth { get; set; }
        public byte FirstDayWeekRow { get; set; }
        public List<CalendarDayInfoDto> Days { get; set; } = new List<CalendarDayInfoDto>();
    }
}
