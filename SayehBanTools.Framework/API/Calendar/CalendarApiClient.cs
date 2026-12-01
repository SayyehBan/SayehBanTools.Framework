using Newtonsoft.Json;
using RestSharp;
using System;
using System.Threading;
using System.Threading.Tasks;

namespace SayehBanTools.Framework.API.Calendar
{
    /// <summary>
    /// کلاینت ساده و یک‌خطی برای فراخوانی سرویس API_Calendar در سایت‌ها و برنامه‌های .NET Framework 4.8.1
    /// </summary>
    public static class CalendarApiClient
    {
        /// <summary>
        /// دریافت متن آماده بنر تقویم روز با مناسبت به زبان دلخواه با یک دستور ساده
        /// مثال خروجی: "تاریخ 2585/09/25 روز پژوهش و فناوری"
        /// </summary>
        public static async Task<string> GetDayBannerTextAsync(
            string apiBaseUrl,
            string languageCode = "fa",
            int? countryNameId = null,
            DateTime? utcDate = null,
            bool nativeDigits = false,
            bool includeHolidayTag = true,
            IRestClient client = null,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            var banner = await GetDayBannerAsync(
                apiBaseUrl,
                languageCode,
                countryNameId,
                utcDate,
                client,
                cancellationToken).ConfigureAwait(false);

            if (banner == null)
                return string.Empty;

            var baseText = nativeDigits ? banner.BannerTextNativeDigits : banner.BannerText;
            if (!includeHolidayTag || !banner.IsHoliday || string.IsNullOrWhiteSpace(banner.HolidayTypeTitle))
                return baseText;

            return $"{baseText} ({banner.HolidayTypeTitle})";
        }

        /// <summary>
        /// دریافت مدل بنر تقویم روز (تاریخ، مناسبت کشوری، مناسبت جهانی، نوع تعطیلی)
        /// </summary>
        public static async Task<CalendarDayBannerDto> GetDayBannerAsync(
            string apiBaseUrl,
            string languageCode = "fa",
            int? countryNameId = null,
            DateTime? utcDate = null,
            IRestClient client = null,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            var tuple = CreateRequest(
                apiBaseUrl,
                "api/Calendar/GetDayBanner",
                languageCode,
                countryNameId,
                utcDate,
                client);

            var response = await tuple.Client.ExecuteAsync(tuple.Request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessful || string.IsNullOrWhiteSpace(response.Content))
                return null;

            return JsonConvert.DeserializeObject<CalendarDayBannerDto>(response.Content);
        }

        /// <summary>
        /// دریافت اطلاعات کامل روز تقویم (معادل time.ir) برحسب کد زبان و کشور
        /// </summary>
        public static async Task<CalendarDayInfoDto> GetTodayAsync(
            string apiBaseUrl,
            string languageCode = "fa",
            int? countryNameId = null,
            DateTime? utcDate = null,
            IRestClient client = null,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            var tuple = CreateRequest(
                apiBaseUrl,
                "api/Calendar/GetToday",
                languageCode,
                countryNameId,
                utcDate,
                client);

            var response = await tuple.Client.ExecuteAsync(tuple.Request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessful || string.IsNullOrWhiteSpace(response.Content))
                return null;

            return JsonConvert.DeserializeObject<CalendarDayInfoDto>(response.Content);
        }

        /// <summary>
        /// دریافت تقویم ماهانه کامل (روزها، مناسبت‌های کشوری و جهانی، تعطیلات هفتگی و مراسمی)
        /// </summary>
        public static async Task<CalendarMonthViewDto> GetMonthCalendarAsync(
            string apiBaseUrl,
            int? year = null,
            int? month = null,
            string languageCode = "fa",
            int? countryNameId = null,
            IRestClient client = null,
            CancellationToken cancellationToken = default(CancellationToken))
        {
            if (string.IsNullOrWhiteSpace(apiBaseUrl))
                throw new ArgumentException("آدرس سرویس API تقویم نمی‌تواند خالی باشد.", nameof(apiBaseUrl));

            if (client == null)
            {
                client = new RestClient(apiBaseUrl.TrimEnd('/'), configureRestClient: opts =>
                {
                    opts.Timeout = TimeSpan.FromSeconds(10);
                });
            }

            var request = new RestRequest("api/Calendar/GetMonthCalendar", Method.Get);
            request.AddQueryParameter("languageCode", string.IsNullOrWhiteSpace(languageCode) ? "fa" : languageCode.Trim().ToLowerInvariant());
            if (year.HasValue) request.AddQueryParameter("year", year.Value);
            if (month.HasValue) request.AddQueryParameter("month", month.Value);
            if (countryNameId.HasValue) request.AddQueryParameter("countryNameId", countryNameId.Value);

            var response = await client.ExecuteAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessful || string.IsNullOrWhiteSpace(response.Content))
                return null;

            return JsonConvert.DeserializeObject<CalendarMonthViewDto>(response.Content);
        }

        internal static (IRestClient Client, RestRequest Request) CreateRequest(
            string apiBaseUrl,
            string endpointPath,
            string languageCode,
            int? countryNameId,
            DateTime? utcDate,
            IRestClient client)
        {
            if (string.IsNullOrWhiteSpace(apiBaseUrl))
                throw new ArgumentException("آدرس سرویس API تقویم نمی‌تواند خالی باشد.", nameof(apiBaseUrl));

            if (client == null)
            {
                client = new RestClient(apiBaseUrl.TrimEnd('/'), configureRestClient: opts =>
                {
                    opts.Timeout = TimeSpan.FromSeconds(10);
                });
            }

            var request = new RestRequest(endpointPath.TrimStart('/'), Method.Get);
            request.AddQueryParameter("languageCode", string.IsNullOrWhiteSpace(languageCode) ? "fa" : languageCode.Trim().ToLowerInvariant());
            if (countryNameId.HasValue)
                request.AddQueryParameter("countryNameId", countryNameId.Value);
            if (utcDate.HasValue)
                request.AddQueryParameter("utcDate", utcDate.Value.ToUniversalTime().ToString("O"));

            return (client, request);
        }
    }
}
