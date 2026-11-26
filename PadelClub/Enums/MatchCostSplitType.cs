namespace PadelPlatform.Domain.Enums;

public enum MatchCostSplitType
{
    Equal = 1,        // تقسیم مساوی هزینه بین بازیکنان
    Custom = 2,       // تعیین سهم دلخواه برای هر بازیکن
    CreatorPays = 3   // پرداخت کل هزینه توسط سازنده
}