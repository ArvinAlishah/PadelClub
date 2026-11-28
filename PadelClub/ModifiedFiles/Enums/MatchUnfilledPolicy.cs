namespace PadelPlatform.Domain.Enums;

public enum MatchUnfilledPolicy
{
    Cancel = 1,       // لغو بازی در صورت تکمیل نشدن ظرفیت
    Continue = 2      // برگزاری بازی با ظرفیت تکمیل‌نشده
}