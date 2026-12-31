using System;
using System.Collections.Generic;
using System.Globalization;

namespace WattTray
{
    internal enum Locale { Zh = 0, En = 1, Ja = 2, Ko = 3 }

    internal static class L
    {
        public static Locale Current { get; private set; } = Detect();
        public static readonly string[] PickerLabels = { "自动", "中文", "EN", "日本語", "한국어" };

        public static Locale Detect(string cultureName = null)
        {
            string name = cultureName ?? CultureInfo.CurrentUICulture.Name;
            if (name.StartsWith("zh", StringComparison.OrdinalIgnoreCase)) return Locale.Zh;
            if (name.StartsWith("ja", StringComparison.OrdinalIgnoreCase)) return Locale.Ja;
            if (name.StartsWith("ko", StringComparison.OrdinalIgnoreCase)) return Locale.Ko;
            return Locale.En;
        }

        public static void Apply(int mode)
        {
            switch (mode)
            {
                case 1: Current = Locale.Zh; break;
                case 2: Current = Locale.En; break;
                case 3: Current = Locale.Ja; break;
                case 4: Current = Locale.Ko; break;
                default: Current = Detect(); break;
            }
        }

        public static string FontFamily
        {
            get
            {
                switch (Current)
                {
                    case Locale.En: return "Segoe UI";
                    case Locale.Ja: return "Yu Gothic UI";
                    case Locale.Ko: return "Malgun Gothic";
                    default: return "Microsoft YaHei UI";
                }
            }
        }

        public static string Currency
        {
            get
            {
                switch (Current)
                {
                    case Locale.En: return "$";
                    case Locale.Ko: return "₩";
                    default: return "¥";
                }
            }
        }

        public static string FormatCost(double wh, double rate)
        {
            double cost = wh * rate / 1000.0;
            string sym = Currency;
            return cost > 0 && cost < .001 ? $"< {sym} 0.001" : $"{sym} {cost:0.000}";
        }

        public static string DatePickerFormat
        {
            get
            {
                switch (Current)
                {
                    case Locale.En: return "yyyy-MM-dd";
                    case Locale.Ja: return "yyyy年MM月dd日";
                    case Locale.Ko: return "yyyy년 MM월 dd일";
                    default: return "yyyy 年 MM 月 dd 日";
                }
            }
        }

        public static string FormatFullDate(DateTime d)
        {
            switch (Current)
            {
                case Locale.En: return d.ToString("MMM d, yyyy", CultureInfo.InvariantCulture);
                case Locale.Ja: return d.ToString("yyyy年M月d日");
                case Locale.Ko: return d.ToString("yyyy년 M월 d일");
                default: return d.ToString("yyyy 年 M 月 d 日");
            }
        }

        public static string FormatYearMonth(DateTime d)
        {
            switch (Current)
            {
                case Locale.En: return d.ToString("MMMM yyyy", CultureInfo.InvariantCulture);
                case Locale.Ja: return d.ToString("yyyy年M月");
                case Locale.Ko: return d.ToString("yyyy년 M월");
                default: return d.ToString("yyyy 年 M 月");
            }
        }

        public static string FormatMonthDay(DateTime d)
        {
            switch (Current)
            {
                case Locale.En: return d.ToString("MMM d", CultureInfo.InvariantCulture);
                case Locale.Ja: return d.ToString("M月d日");
                case Locale.Ko: return d.ToString("M월 d일");
                default: return d.ToString("M 月 d 日");
            }
        }

        public static string[] Weekdays
        {
            get
            {
                switch (Current)
                {
                    case Locale.En: return new[] { "Mon", "Tue", "Wed", "Thu", "Fri", "Sat", "Sun" };
                    case Locale.Ja: return new[] { "月", "火", "水", "木", "金", "土", "日" };
                    case Locale.Ko: return new[] { "월", "화", "수", "목", "금", "토", "일" };
                    default: return new[] { "一", "二", "三", "四", "五", "六", "日" };
                }
            }
        }

        public static string FormatDuration(double s)
        {
            int h = (int)(s / 3600), m = (int)(s % 3600 / 60), sec = (int)(s % 60);
            switch (Current)
            {
                case Locale.En: return s >= 3600 ? $"{h}h {m}m" : s >= 60 ? $"{m}m {sec}s" : $"{s:0}s";
                case Locale.Ja: return s >= 3600 ? $"{h} 時間 {m} 分" : s >= 60 ? $"{m} 分 {sec} 秒" : $"{s:0} 秒";
                case Locale.Ko: return s >= 3600 ? $"{h}시간 {m}분" : s >= 60 ? $"{m}분 {sec}초" : $"{s:0}초";
                default: return s >= 3600 ? $"{h} 小时 {m} 分" : s >= 60 ? $"{m} 分 {sec} 秒" : $"{s:0} 秒";
            }
        }

        internal static readonly Dictionary<string, (string En, string Ja, string Ko)> Table = new Dictionary<string, (string, string, string)>
        {
            // Navigation & Chrome
            ["WattTray  ·  能耗与散热"] = ("WattTray  ·  Power & Cooling", "WattTray  ·  電力と冷却", "WattTray  ·  전력 및 쿨링"),
            ["能耗概览"] = ("Overview", "電力概要", "전력 개요"),
            ["历史日历"] = ("History", "履歴カレンダー", "기록 달력"),
            ["软件排行"] = ("Apps", "アプリ別", "앱별 소비"),
            ["风扇散热"] = ("Fans", "ファン制御", "팬 제어"),
            ["设置"] = ("Settings", "設定", "설정"),
            ["浅色模式"] = ("Light", "ライト", "라이트 모드"),
            ["深色模式"] = ("Dark", "ダーク", "다크 모드"),
            ["按进程名搜索"] = ("Search by process name", "プロセス名で検索", "프로세스 이름으로 검색"),
            ["选择日期"] = ("Select date", "日付を選択", "날짜 선택"),
            ["整机"] = ("System", "本体", "시스템"),
            ["墙插估算"] = ("Wall Est.", "壁コン", "콘센트"),
            ["交还主板失败"] = ("Handback failed", "戻し失敗", "반환 실패"),
            ["采集重试中"] = ("Retrying…", "再試行中", "재시도 중"),
            ["调速中 · 2 秒"] = ("Active · 2s", "制御中 · 2秒", "제어 중 · 2초"),
            ["游戏交还主板"] = ("Game handback", "ゲーム時戻し", "게임 보드반환"),
            ["采集中 · {0} 秒"] = ("Sampling · {0}s", "計測中 · {0}秒", "측정 중 · {0}초"),
            ["更新于 {0}"] = ("Updated {0}", "更新 {0}", "업데이트 {0}"),
            ["采集异常，正在重试。{0}"] = ("Sampling error, retrying. {0}", "計測エラー、再試行中。{0}", "측정 오류, 재시도 중. {0}"),

            // Tray
            ["打开 WattTray"] = ("Open WattTray", "WattTray を開く", "WattTray 열기"),
            ["恢复主板控制"] = ("Restore Board Control", "マザー制御に戻す", "메인보드 제어 복원"),
            ["退出并停止记录"] = ("Exit & Stop", "終了して記録停止", "종료 및 기록 중지"),
            ["WattTray · 正在采样"] = ("WattTray · Sampling", "WattTray · 計測中", "WattTray · 측정 중"),
            ["WattTray · 交还主板失败，请立即检查散热"] = ("WattTray · Handback failed, check cooling", "WattTray · 制御戻し失敗、冷却を確認", "WattTray · 보드 반환 실패, 쿨링 확인"),
            ["WattTray · 采集异常，正在重试"] = ("WattTray · Sampling error, retrying", "WattTray · 計測エラー、再試行中", "WattTray · 측정 오류, 재시도 중"),
            ["WattTray · 风扇"] = ("WattTray · Fans", "WattTray · ファン", "WattTray · 팬"),
            ["调速中"] = ("Active", "制御中", "제어 중"),
            ["整机估算"] = ("System", "本体推定", "시스템"),
            ["读数不全"] = ("Partial", "一部欠落", "일부 누락"),
            ["核显不另计"] = ("iGPU in CPU", "iGPUはCPU含", "내장GPU 포함"),
            ["独显休眠"] = ("dGPU Asleep", "dGPU休止", "외장GPU 절전"),

            // Device & Supply
            ["自动"] = ("Auto", "自動", "자동"),
            ["台式机"] = ("Desktop", "デスクトップ", "데스크톱"),
            ["笔记本"] = ("Laptop", "ノート", "노트북"),
            ["自动 ({0})"] = ("Auto ({0})", "自動 ({0})", "자동 ({0})"),
            ["自动({0})"] = ("Auto ({0})", "自動({0})", "자동({0})"),
            ["未知主板"] = ("Unknown Board", "不明なマザーボード", "알 수 없는 메인보드"),
            ["白牌"] = ("White", "White", "화이트"),
            ["铜牌"] = ("Bronze", "Bronze", "브론즈"),
            ["银牌"] = ("Silver", "Silver", "실버"),
            ["金牌"] = ("Gold", "Gold", "골드"),
            ["白金"] = ("Platinum", "Platinum", "플래티넘"),
            ["钛金"] = ("Titanium", "Titanium", "티타늄"),
            ["普通标配"] = ("Standard", "標準アダプタ", "표준 어댑터"),
            ["高效原装"] = ("Efficient", "高効率純正", "고효율 정품"),
            ["氮化镓 GaN"] = ("GaN PD", "GaN 充電器", "GaN 충전기"),
            ["旗舰 EPR"] = ("EPR Pro", "EPR 高出力", "EPR 고출력"),
            ["标配"] = ("Std", "標準", "표준"),
            ["高效"] = ("Eff", "高効率", "고효율"),
            ["GaN"] = ("GaN", "GaN", "GaN"),
            ["EPR"] = ("EPR", "EPR", "EPR"),

            // Supply Panel
            ["笔记本电源适配器"] = ("Laptop Power Adapter", "ノートPC電源アダプタ", "노트북 전원 어댑터"),
            ["电源规格"] = ("Power Supply", "電源仕様", "전원 사양"),
            ["电源适配器"] = ("Power Adapter", "電源アダプタ", "전원 어댑터"),
            ["额定输出"] = ("Rated Output", "定格出力", "정격 출력"),
            ["笔记本适配器 · 可自定义 {0} 至 {1} W"] = ("Laptop adapter · Custom {0}–{1} W", "ノート用 · {0}〜{1} W カスタム可", "노트북 어댑터 · {0}–{1} W 사용자 지정"),
            ["台式机 ATX · 可自定义 {0} 至 {1} W"] = ("Desktop ATX · Custom {0}–{1} W", "デスクトップ ATX · {0}〜{1} W 可", "데스크톱 ATX · {0}–{1} W 사용자 지정"),
            ["自定义 {0} W"] = ("Custom {0} W", "カスタム {0} W", "사용자 {0} W"),
            ["自定义瓦数"] = ("Custom Watts", "カスタム W", "직접 입력"),
            ["适配器额定输出 (W)"] = ("Adapter Rated Output (W)", "アダプタ定格出力 (W)", "어댑터 정격 출력 (W)"),
            ["电源额定输出 (W)"] = ("PSU Rated Output (W)", "電源定格出力 (W)", "파워 정격 출력 (W)"),
            ["市电电压"] = ("Mains Voltage", "入力電圧", "입력 전압"),
            ["适配器效率等级（DoE VI / CoC Tier 2 / GaN）"] = ("Adapter Efficiency Tier (DoE VI / CoC Tier 2 / GaN)", "アダプタ効率クラス（DoE VI / CoC Tier 2 / GaN）", "어댑터 효율 등급 (DoE VI / CoC Tier 2 / GaN)"),
            ["80 PLUS 效率等级"] = ("80 PLUS Efficiency Rating", "80 PLUS 効率ランク", "80 PLUS 효율 등급"),
            ["按负载率估算转换效率"] = ("Estimated efficiency by load", "負荷率ごとの変換効率推定", "부하율별 변환 효율 추정"),
            ["{0}% 负载"] = ("{0}% Load", "{0}% 負荷", "{0}% 부하"),
            ["切换设备类型将同步应用推荐负载与基线，保存后仅影响新记录。"] = ("Switching device applies default loads/baselines for new records.", "種別変更で推奨負荷と基準値を適用（新規記録のみ反映）。", "기기 전환 시 권장 부하와 기준값이 새 기록에 적용됩니다."),
            ["参考曲线用于估算，保存后仅影响新记录。"] = ("Reference curve for estimation; affects new records only.", "推定用の参考曲線です。保存後の新規記録にのみ反映。", "추정용 참고 곡선이며 저장 후 새 기록에만 적용됩니다."),
            ["取消"] = ("Cancel", "キャンセル", "취소"),
            ["确定"] = ("OK", "OK", "확인"),
            ["保存"] = ("Save", "保存", "저장"),
            ["保存配置"] = ("Save", "保存", "설정 저장"),

            // Overview
            ["墙插功耗估算"] = ("Wall Power Est.", "壁コン消費電力", "콘센트 소비전력"),
            ["整机功耗估算"] = ("System Power Est.", "本体消費電力", "시스템 소비전력"),
            ["电池供电 · 暂停计费"] = ("On battery · Billing paused", "バッテリー駆動 · 課金一時停止", "배터리 사용 · 요금 일시정지"),
            ["供电未知 · 暂停计费"] = ("Power unknown · Billing paused", "電源状態不明 · 課金一時停止", "전원 불명 · 요금 일시정지"),
            ["今日峰值   {0}"] = ("Today peak  {0}", "本日ピーク  {0}", "오늘 최고  {0}"),
            ["等待硬件读数"] = ("Waiting for sensors", "センサー待機中", "센서 대기 중"),
            ["缺少 CPU 功耗"] = ("CPU power unavailable", "CPU電力取得不可", "CPU 전력 없음"),
            ["多独显 · 仅采集一块"] = ("Multi-dGPU · Reading 1", "複数dGPU · 1基のみ", "다중 GPU · 1개만 측정"),
            ["缺少显卡功耗"] = ("GPU power unavailable", "GPU電力取得不可", "GPU 전력 없음"),
            ["剩余电量"] = ("Battery", "残量", "배터리"),
            ["适配器负载"] = ("Load", "アダプタ負荷", "어댑터 부하"),
            ["电源负载"] = ("Load", "電源負荷", "파워 부하"),
            ["点击切换设备类型与电源规格"] = ("Click to configure device & power supply", "クリックして機器種別と電源仕様を変更", "클릭하여 기기 유형 및 전원 사양 변경"),
            ["CPU · 核显"] = ("CPU · iGPU", "CPU · iGPU", "CPU · 내장GPU"),
            ["核显 (iGPU)"] = ("iGPU", "内蔵GPU", "내장 GPU"),
            ["独立显卡"] = ("Discrete GPU", "外部GPU", "외장 GPU"),
            ["集成显卡 · 不单独分摊功耗"] = ("Integrated GPU · Included in CPU package", "内蔵GPU · CPUパッケージに含まれます", "내장 GPU · CPU 패키지에 포함됨"),
            ["{0} · 核显不另计"] = ("{0} · incl. iGPU", "{0} · iGPU含む", "{0} · 내장GPU 포함"),
            ["不单独计量"] = ("In CPU Pkg", "CPUに含む", "CPU에 포함"),
            ["以 CPU 封装读数为准"] = ("Included in CPU package reading", "CPUパッケージ電力に含まれます", "CPU 패키지 전력에 포함됨"),
            ["休眠中"] = ("Asleep", "休止中", "절전 중"),
            ["今日 {0}"] = ("Today {0}", "本日 {0}", "오늘 {0}"),
            ["负载 {0}%"] = ("Load {0}%", "負荷 {0}%", "부하 {0}%"),
            ["电池供电"] = ("On Battery", "バッテリー", "배터리 사용"),
            ["供电未知"] = ("Power Unknown", "電源不明", "전원 불명"),
            ["辅助放电"] = ("Discharging", "補助放電中", "보조 방전"),
            ["充电中"] = ("Charging", "充電中", "충전 중"),
            ["暂无充放电功率"] = ("No charge rate", "充放電電力なし", "충방전 전력 없음"),
            ["充电 {0}"] = ("Charge {0}", "充電 {0}", "충전 {0}"),
            ["放电 {0}"] = ("Drain {0}", "放電 {0}", "방전 {0}"),
            ["墙插估算不含电池充电"] = ("Wall est. excludes battery charging", "壁コン推定は充電電力を除く", "콘센트 추정은 배터리 충전 제외"),
            ["整机用电继续按硬件读数统计"] = ("System usage still tracked by sensors", "本体電力量はセンサーで継続計測", "시스템 사용량은 계속 기록됨"),
            ["电池读数来自 Windows，点击查看适配器规格"] = ("Battery data from Windows; click for adapter specs", "Windows のバッテリー情報。クリックでアダプタ設定", "Windows 배터리 정보. 클릭하여 어댑터 설정"),
            ["适配器效率"] = ("Efficiency", "アダプタ効率", "어댑터 효율"),
            ["电源效率"] = ("Efficiency", "電源効率", "파워 효율"),
            ["损耗 {0} W"] = ("Loss {0} W", "損失 {0} W", "손실 {0} W"),
            ["功耗趋势"] = ("Power Trend", "消費電力推移", "전력 추이"),
            ["窗口均值 {0} W   ·   峰值 {1} W"] = ("Avg {0} W   ·   Peak {1} W", "平均 {0} W   ·   最大 {1} W", "평균 {0} W   ·   최고 {1} W"),
            ["墙插"] = ("Wall", "壁コン", "콘센트"),
            ["1 分钟"] = ("1m", "1分", "1분"),
            ["5 分钟"] = ("5m", "5分", "5분"),
            ["15 分钟"] = ("15m", "15分", "15분"),
            ["1 小时"] = ("1h", "1時間", "1시간"),
            ["用电统计"] = ("Energy Usage", "電力量統計", "전력 사용량"),
            ["今日"] = ("Today", "今日", "오늘"),
            ["近 7 天"] = ("7 Days", "7日間", "최근 7일"),
            ["本周"] = ("Week", "今週", "이번 주"),
            ["运行"] = ("Active", "稼働", "활성"),
            ["休眠"] = ("Sleep", "スリープ", "절전"),
            ["今日明细"] = ("Today Breakdown", "本日の内訳", "오늘 상세"),
            ["近 7 天明细"] = ("7-Day Breakdown", "過去7日の内訳", "최근 7일 상세"),
            ["本周明细"] = ("Week Breakdown", "今週の内訳", "이번 주 상세"),
            ["部分电费  "] = ("Partial Cost  ", "一部料金  ", "일부 요금  "),
            ["电费  "] = ("Cost  ", "電気代  ", "요금  "),
            ["运行均值"] = ("Active Avg", "稼働平均", "활성 평균"),
            ["休眠均值"] = ("Sleep Avg", "スリープ平均", "절전 평균"),
            ["休眠用电"] = ("Sleep Usage", "スリープ消費", "절전 사용량"),
            ["日均用电"] = ("Daily Avg", "1日平均", "일평균"),

            // Charts
            ["等待功耗读数…"] = ("Waiting for power readings…", "電力データ待機中…", "전력 데이터 대기 중…"),
            ["负载 {0}%   ·   输出 {1} W   ·   效率 {2}%   ·   墙插 {3} W"] = ("Load {0}%  ·  Out {1} W  ·  Eff {2}%  ·  Wall {3} W", "負荷 {0}%  ·  出力 {1} W  ·  効率 {2}%  ·  壁コン {3} W", "부하 {0}%  ·  출력 {1} W  ·  효율 {2}%  ·  콘센트 {3} W"),
            ["未来时段"] = ("Future", "未来", "예정"),
            ["无记录"] = ("No data", "記録なし", "기록 없음"),
            ["该时段暂无记录"] = ("No records for this period", "この期間の記録はありません", "이 기간의 기록이 없습니다"),

            // Calendar & Reports
            ["CSV 文件|*.csv"] = ("CSV Files|*.csv", "CSV ファイル|*.csv", "CSV 파일|*.csv"),
            ["导出失败"] = ("Export Failed", "エクスポート失敗", "내보내기 실패"),
            ["导出当月 CSV"] = ("Export CSV", "CSV 出力", "CSV 내보내기"),
            ["本地小时,CPU Wh,GPU Wh,其他估算 Wh,运行秒,休眠秒,休眠直流估算 Wh,整机估算 Wh,墙插估算 Wh,CPU 有效秒,GPU 有效秒,读数缺失"] =
                ("Local Hour,CPU Wh,GPU Wh,Other Est Wh,Active Sec,Sleep Sec,Sleep DC Wh,System Wh,Wall Est Wh,CPU Valid Sec,GPU Valid Sec,Partial",
                 "ローカル時刻,CPU Wh,GPU Wh,その他推定 Wh,稼働秒,スリープ秒,スリープDC Wh,本体推定 Wh,壁コン推定 Wh,CPU有効秒,GPU有効秒,データ欠落",
                 "로컬 시각,CPU Wh,GPU Wh,기타 추정 Wh,활성 초,절전 초,절전 DC Wh,시스템 추정 Wh,콘센트 추정 Wh,CPU 유효 초,GPU 유효 초,일부 누락"),
            ["部分读数"] = ("Partial", "一部欠落", "일부 누락"),
            ["今天"] = ("Today", "今日", "오늘"),
            ["月累计"] = ("Monthly", "月累計", "월 누적"),
            ["月电费（部分）"] = ("Cost (Part)", "月電気代(一部)", "월 요금(일부)"),
            ["月度电费"] = ("Month Cost", "月間電気代", "월간 요금"),
            ["日均电费"] = ("Daily Cost", "1日電気代", "일평균 요금"),
            ["{0}   ·   {1}   ·   当日电费 {2}"] = ("{0}  ·  {1}  ·  Cost {2}", "{0}  ·  {1}  ·  電気代 {2}", "{0}  ·  {1}  ·  요금 {2}"),
            ["{0}   ·   无记录"] = ("{0}  ·  No data", "{0}  ·  記録なし", "{0}  ·  기록 없음"),
            ["共记录 {0} 天    ·    每日用电量以 Wh 计"] = ("{0} days recorded   ·   Daily values in Wh", "{0} 日記録   ·   日別単位 Wh", "{0}일 기록   ·   일별 단위 Wh"),
            ["{0}  ·  用电明细"] = ("{0}  ·  Usage Details", "{0}  ·  使用内訳", "{0}  ·  사용 상세"),
            ["暂无记录"] = ("No Data", "記録なし", "기록 없음"),
            ["{0} 度   ·   当日电费 {1}{2}"] = ("{0} kWh  ·  Cost {1}{2}", "{0} kWh  ·  電気代 {1}{2}", "{0} kWh  ·  요금 {1}{2}"),
            ["（部分读数）"] = (" (partial)", "（一部欠落）", " (일부 누락)"),
            ["选择日历中有用电数据的日期"] = ("Select a date with recorded data", "記録のある日付を選択してください", "기록이 있는 날짜를 선택하세요"),
            ["运行 {0}    ·    休眠 {1}"] = ("Active {0}   ·   Sleep {1}", "稼働 {0}   ·   スリープ {1}", "활성 {0}   ·   절전 {1}"),
            ["分时用电"] = ("Hourly Usage", "時間別使用量", "시간대별 사용량"),

            // Apps
            ["实时"] = ("Live", "リアルタイム", "실시간"),
            ["搜索进程"] = ("Search", "検索", "검색"),
            ["排名"] = ("#", "順位", "순위"),
            ["进程名"] = ("Process", "プロセス名", "프로세스"),
            ["相对用量"] = ("Share", "相対使用量", "상대 비율"),
            ["合计"] = ("Total", "合計", "합계"),
            ["软件统计已关闭，可在设置中开启"] = ("App tracking is off; enable in Settings", "アプリ計測はオフです（設定で有効化）", "앱별 측정이 꺼져 있습니다 (설정에서 켜기)"),
            ["没有匹配的进程"] = ("No matching processes", "一致するプロセスがありません", "일치하는 프로세스가 없습니다"),
            ["等待软件能耗数据…"] = ("Waiting for app energy data…", "アプリ電力データ待機中…", "앱 전력 데이터 대기 중…"),
            ["共 {0} 项   ·   核显以 CPU 封装读数为准，不单独分摊"] = ("{0} apps  ·  iGPU is included in CPU package", "{0} 件  ·  iGPUはCPUパッケージに含む", "{0}개 앱  ·  내장GPU는 CPU 패키지에 포함"),
            ["共 {0} 项   ·   GPU 列仅分摊独立显卡功耗，核显不另计"] = ("{0} apps  ·  GPU column tracks discrete GPU only", "{0} 件  ·  GPU列は外部GPUのみ計上", "{0}개 앱  ·  GPU 열은 외장 GPU만 집계"),
            ["共 {0} 项   ·   按同名进程合并，依据 CPU 时间与 GPU 引擎活动估算"] = ("{0} apps  ·  Grouped by name via CPU time & GPU engines", "{0} 件  ·  同名プロセス合算（CPU時間・GPU稼働から推定）", "{0}개 앱  ·  프로세스별 합산 (CPU 시간 및 GPU 엔진 기준)"),
            ["近 7 天分时用电"] = ("7-Day Hourly Energy", "過去7日間の時間別消費", "최근 7일 시간별 전력"),
            ["{0}   ·   近 7 天分时用电"] = ("{0}  ·  7-Day Hourly Energy", "{0}  ·  過去7日間の時間別消費", "{0}  ·  최근 7일 시간별 전력"),

            // Settings
            ["本地存储   ·   不检查更新"] = ("Local storage  ·  Offline only", "ローカル保存  ·  通信なし", "로컬 저장  ·  오프라인 전용"),
            ["能耗与电费"] = ("Power & Tariff", "電力と電気料金", "전력 및 전기요금"),
            ["收起校准"] = ("Hide Tuning", "調整を隠す", "고급 숨기기"),
            ["高级校准"] = ("Calibration", "詳細調整", "고급 보정"),
            ["电价"] = ("Electricity Rate", "電気料金単価", "전기요금 단가"),
            ["按墙插用电量计算"] = ("Calculated from wall energy", "壁コン電力量で計算", "콘센트 전력량 기준 계산"),
            ["元 / 度"] = ("/ kWh", "円/kWh", "원/kWh"),
            ["{0} · {1} V 参考曲线"] = ("{0} · {1} V curve", "{0} · {1} V 参考曲線", "{0} · {1} V 참고 곡선"),
            ["其他负载"] = ("Other Load", "その他負荷", "기타 부하"),
            ["含屏幕背光、主板、内存、硬盘与网卡"] = ("Display, board, RAM, SSD & Wi-Fi", "液晶・マザー・メモリ・SSD・無線", "디스플레이·보드·RAM·SSD·Wi-Fi"),
            ["含主板、内存、硬盘与风扇"] = ("Motherboard, RAM, drives & fans", "マザーボード・メモリ・SSD・ファン", "메인보드·RAM·저장장치·팬"),
            ["休眠功耗"] = ("Sleep Power", "スリープ電力", "절전 전력"),
            ["外接电源时的休眠墙插功耗"] = ("Wall draw during AC sleep", "AC接続スリープ時の壁コン電力", "전원 연결 절전 시 콘센트 전력"),
            ["GPU 空闲基线"] = ("GPU Idle Baseline", "GPU アイドル基準", "GPU 유휴 기준"),
            ["核显不单独分摊"] = ("iGPU not attributed separately", "iGPUは個別配分しません", "내장GPU는 별도 분배 안 함"),
            ["仅分摊超出基线的独立显卡功耗"] = ("Attributes dGPU draw above idle", "基準超過分の外部GPU電力を配分", "기준 초과 외장 GPU 전력만 분배"),
            ["CPU 空闲基线"] = ("CPU Idle Baseline", "CPU アイドル基準", "CPU 유휴 기준"),
            ["仅在缺少核心功耗时用于分摊"] = ("Used when core meter is unavailable", "コア電力未取得時の配分に使用", "코어 전력 미지원 시 분배에 사용"),
            ["当前估算方式"] = ("Current Estimation Model", "現在の推定方式", "현재 추정 방식"),
            ["电池供电时只记录设备用电，暂停累计电费。"] = ("On battery: tracks device Wh only, pauses wall billing.", "バッテリー時は本体電力量のみ記録し課金を停止。", "배터리 사용 시 기기 전력만 기록하고 요금을 중지합니다."),
            ["按电源效率估算墙插用电，按电价计算电费。"] = ("Estimates wall Wh via PSU curve and calculates cost.", "電源効率曲線から壁コン電力量と電気代を推定。", "전원 효율 곡선으로 콘센트 전력과 요금을 추정합니다."),
            ["笔记本负载"] = ("Laptop Profile", "ノートPC負荷", "노트북 부하"),
            ["台式机负载"] = ("Desktop Profile", "デスクトップ負荷", "데스크톱 부하"),
            ["其他硬件 {0} W    ·    休眠 {1} W"] = ("Other {0} W   ·   Sleep {1} W", "その他 {0} W   ·   スリープ {1} W", "기타 {0} W   ·   절전 {1} W"),
            ["核显功耗随 CPU 统计"] = ("iGPU power included in CPU package", "iGPU電力はCPUと一緒に計測", "내장GPU 전력은 CPU에 합산"),
            ["空闲基线    CPU {0} W    ·    GPU {1} W"] = ("Idle base   CPU {0} W   ·   GPU {1} W", "アイドル基準  CPU {0} W  ·  GPU {1} W", "유휴 기준   CPU {0} W   ·   GPU {1} W"),
            ["默认值即可使用。有实测数据时，可在高级校准中调整。"] = ("Defaults work out of the box; fine-tune via Calibration.", "初期値のまま利用可。実測値があれば詳細調整できます。", "기본값으로 바로 사용 가능하며 고급 보정에서 조정할 수 있습니다."),
            ["电价影响历史电费，其他参数仅影响新记录。"] = ("Rate updates past cost; other changes apply to new records.", "単価は過去料金に反映。他は新規記録にのみ適用。", "단가는 과거 요금에 반영, 기타 항목은 새 기록에만 적용."),
            ["后台与外观"] = ("General & Appearance", "一般・外観", "일반 및 화면"),
            ["登录后静默启动"] = ("Start minimized at sign-in", "サインイン時に自動起動", "로그인 시 트레이로 시작"),
            ["按软件记录能耗"] = ("Track per-app energy", "アプリ別電力を記録", "앱별 전력 기록"),
            ["界面语言"] = ("Language", "表示言語", "언어"),
            ["无法设置登录启动"] = ("Failed to set auto-start", "自動起動の設定に失敗", "자동 시작 설정 실패"),
            ["本机设备"] = ("This Device", "このデバイス", "이 장치"),
            ["{0}（核显 · 不另计）"] = ("{0} (iGPU · in CPU)", "{0}（内蔵GPU · CPU含）", "{0} (내장GPU · CPU 포함)"),
            ["{0}  +  {1}（核显）"] = ("{0}  +  {1} (iGPU)", "{0}  +  {1}（内蔵GPU）", "{0}  +  {1} (내장GPU)"),
            ["{0}   ·   识别：{1}{2}"] = ("{0}  ·  Detected: {1}{2}", "{0}  ·  検出: {1}{2}", "{0}  ·  감지: {1}{2}"),
            ["（有电池）"] = (" (Battery)", "（バッテリー）", " (배터리)"),
            ["管理员"] = ("Admin", "管理者", "관리자"),
            ["普通用户"] = ("Standard", "標準ユーザー", "일반 사용자"),
            ["{0}   ·   能耗统计无需安装 PawnIO"] = ("{0}  ·  No PawnIO needed for power", "{0}  ·  電力計測に PawnIO 不要", "{0}  ·  전력 측정에 PawnIO 불필요"),
            ["打开数据目录"] = ("Open Data Folder", "データフォルダ", "데이터 폴더"),

            // Sensors & GPU sources
            ["等待采样"] = ("Waiting", "待機中", "대기 중"),
            ["系统未提供 CPU 封装功耗"] = ("CPU package power unavailable", "CPUパッケージ電力未提供", "CPU 패키지 전력 미지원"),
            ["暂无显卡功耗读数"] = ("No GPU power reading", "GPU電力読取なし", "GPU 전력 없음"),
            ["独显休眠 · 暂停轮询"] = ("dGPU asleep · Polling paused", "dGPU休止 · ポーリング停止", "외장GPU 절전 · 폴링 일시정지"),
            ["驱动未提供可用读数"] = ("Driver reading unavailable", "ドライバから読取不可", "드라이버 값 없음"),
            ["{0} · 功耗不可用"] = ("{0} · Power N/A", "{0} · 電力不可", "{0} · 전력 불가"),
            ["ADLX · 整卡"] = ("ADLX · Board", "ADLX · ボード", "ADLX · 보드"),
            ["ADLX · GPU"] = ("ADLX · GPU", "ADLX · GPU", "ADLX · GPU"),
            ["进程列表过大"] = ("Process list too large", "プロセス一覧が大きすぎます", "프로세스 목록이 너무 큽니다"),
            ["无法读取进程计时"] = ("Unable to read process times", "プロセス時間を取得できません", "프로세스 시간을 읽을 수 없습니다"),

            // Fan Dialogs & Controls
            ["触发温度 ({0}–{1} °C)"] = ("Trigger Temp ({0}–{1} °C)", "温度 ({0}–{1} °C)", "온도 ({0}–{1} °C)"),
            ["转速占空比 ({0}–{1}%)"] = ("Fan Duty ({0}–{1}%)", "デューティ ({0}–{1}%)", "팬 속도 ({0}–{1}%)"),
            ["游戏 / 显卡高载触发阈值"] = ("Game / High GPU Thresholds", "ゲーム / GPU高負荷しきい値", "게임 / GPU 고부하 임계값"),
            ["检测到全屏 3D 游戏，或满足以下任一显卡阈值持续 4 秒，即自动将风扇交还主板 BIOS 控制："] =
                ("Hand back fan control to BIOS on fullscreen 3D games or when either GPU limit holds for 4s:",
                 "フルスクリーン3Dゲーム、または以下のGPUしきい値が4秒続くとマザーBIOSへ制御を戻します：",
                 "전체 화면 3D 게임이거나 아래 GPU 기준이 4초 이상 유지되면 메인보드 BIOS로 제어를 반환합니다:"),
            ["显卡占用率 ≥ (%)"] = ("GPU Usage ≥ (%)", "GPU使用率 ≥ (%)", "GPU 사용률 ≥ (%)"),
            ["显卡功耗 ≥ (W)"] = ("GPU Power ≥ (W)", "GPU電力 ≥ (W)", "GPU 전력 ≥ (W)"),
            ["重命名风扇通道"] = ("Rename Fan Channel", "ファン名を変更", "팬 이름 변경"),
            ["显卡风扇"] = ("GPU Fan", "GPUファン", "GPU 팬"),
            ["显卡风扇 #{0}"] = ("GPU Fan #{0}", "GPUファン #{0}", "GPU 팬 #{0}"),
            ["显卡主扇"] = ("GPU Primary", "GPUメイン", "GPU 메인"),
            ["显卡辅扇"] = ("GPU Aux", "GPUサブ", "GPU 보조"),
            ["CPU 风扇"] = ("CPU Fan", "CPUファン", "CPU 팬"),
            ["CPU 辅扇"] = ("CPU Opt", "CPU補助", "CPU 보조"),
            ["机箱前风"] = ("Front Intake", "前面ファン", "전면 팬"),
            ["机箱后风"] = ("Rear Exhaust", "背面ファン", "후면 팬"),
            ["机箱顶风"] = ("Top Exhaust", "天面ファン", "상단 팬"),
            ["水冷排扇"] = ("Radiator Fan", "ラジエーター", "라디에이터"),
            ["{0}  ·  {1}  ·  原始通道 {2}"] = ("{0}  ·  {1}  ·  Raw: {2}", "{0}  ·  {1}  ·  元の名前: {2}", "{0}  ·  {1}  ·  원본: {2}"),
            ["快捷命名（点击填入，最多 20 字）："] = ("Quick presets (max 20 chars):", "プリセット（最大20文字）：", "빠른 이름 (최대 20자):"),
            ["恢复默认"] = ("Reset", "初期値", "초기화"),
            ["显卡"] = ("GPU", "GPU", "GPU"),
            ["主板"] = ("MB", "MB", "보드"),
            ["保护 {0} °C · {1}%"] = ("Limit {0} °C · {1}%", "保護 {0} °C · {1}%", "보호 {0} °C · {1}%"),

            // Fan Page
            ["重试交还主板"] = ("Retry Handback", "戻し再試行", "반환 재시도"),
            ["全部交还主板"] = ("Hand All Back", "すべて戻す", "모두 반환"),
            ["重新检测主板"] = ("Rescan Board", "再スキャン", "보드 재스캔"),
            ["管理员检测主板"] = ("Scan as Admin", "管理者で検出", "관리자 스캔"),
            ["风扇通道"] = ("Fan Channels", "ファン一覧", "팬 채널"),
            ["主板 {0}/{1} 路  ·  显卡 {2} 路"] = ("MB {0}/{1}  ·  GPU {2}", "MB {0}/{1}  ·  GPU {2}", "보드 {0}/{1}  ·  GPU {2}"),
            ["显卡 {0} 路  ·  主板待检测"] = ("GPU {0}  ·  MB unscanned", "GPU {0}  ·  MB未検出", "GPU {0}  ·  보드 미스캔"),
            ["{0} 路有效转速"] = ("{0} active RPM", "{0} 系統RPM有効", "{0}개 RPM 감지"),
            ["检测到其他控扇程序"] = ("Other fan tool running", "他のファン制御ソフト検出", "다른 팬 제어 앱 실행 중"),
            ["笔记本通常由 EC 控制散热"] = ("Laptop fans are EC-managed", "ノートは通常ECがファン制御", "노트북 팬은 EC에서 제어"),
            ["未检测到 PawnIO"] = ("PawnIO not detected", "PawnIO 未検出", "PawnIO 미감지"),
            ["需要管理员权限检测主板"] = ("Admin required to scan board", "検出には管理者権限が必要", "보드 스캔에 관리자 권한 필요"),
            ["正在探测主板…"] = ("Scanning motherboard…", "マザーボードをスキャン中…", "메인보드 스캔 중…"),
            ["未检测到标准主板风扇接口"] = ("No standard Super I/O fans", "標準Super I/Oファン未検出", "표준 Super I/O 팬 없음"),
            ["尚未发现风扇通道"] = ("No fan channels found", "ファンが見つかりません", "팬 채널을 찾지 못함"),
            ["请先退出 FanControl 或 SpeedFan。"] = ("Close FanControl or SpeedFan first.", "FanControl / SpeedFan を終了してください。", "FanControl 또는 SpeedFan을 종료하세요."),
            ["多数笔记本不开放标准 Super I/O 调速，不影响能耗统计。"] = ("Most laptops lock EC fan control; power tracking still works.", "多くのノートはSuper I/O非公開ですが電力計測に影響なし。", "노트북은 EC 잠금이 많아도 전력 측정은 정상 동작합니다."),
            ["仅检测和调节主板风扇需要 PawnIO（pawnio.eu）。"] = ("PawnIO (pawnio.eu) is only needed for board fans.", "マザーボードのファン制御のみ PawnIO が必要です。", "메인보드 팬 제어에만 PawnIO(pawnio.eu)가 필요합니다."),
            ["在右上方授权后即可检测主板风扇。"] = ("Click Scan as Admin above to detect board fans.", "右上のボタンから管理者権限で検出できます。", "오른쪽 위 버튼으로 관리자 권한 스캔을 실행하세요."),
            ["请检查 BIOS 风扇设置，程序会自动重试。"] = ("Check BIOS fan settings; retries automatically.", "BIOS設定を確認してください。自動で再試行します。", "BIOS 팬 설정을 확인하세요. 자동으로 재시도합니다."),
            ["日常能耗统计无需安装驱动"] = ("No extra driver needed for power tracking", "日常の電力計測にドライバは不要です", "일상 전력 측정에는 드라이버가 필요 없습니다"),
            ["检测不会自动接管风扇"] = ("Scanning never takes fan control", "スキャンだけでは制御を奪いません", "스캔만으로 팬 제어를 가져오지 않습니다"),
            ["只读"] = ("Read-only", "読取専用", "읽기 전용"),
            ["无信号"] = ("No RPM", "信号なし", "신호 없음"),
            ["显卡自动 · 低温停转"] = ("GPU Auto · 0 RPM stop", "GPU自動 · 低温停止", "GPU 자동 · 저온 정지"),
            ["显卡自动 · {0}%"] = ("GPU Auto · {0}%", "GPU自動 · {0}%", "GPU 자동 · {0}%"),
            ["显卡固件自动"] = ("GPU VBIOS Auto", "GPU VBIOS自動", "GPU VBIOS 자동"),
            ["已停转 (目标 0%)"] = ("Stopped (0%)", "停止中 (目標0%)", "정지됨 (목표 0%)"),
            ["接管中 · 目标 {0}%"] = ("Active · Target {0}%", "制御中 · 目標 {0}%", "제어 중 · 목표 {0}%"),
            ["上次 {0} RPM · {1}"] = ("Last {0} RPM · {1}", "前回 {0} RPM · {1}", "이전 {0} RPM · {1}"),
            ["主板自动"] = ("Board Auto", "マザー自動", "보드 자동"),
            ["只读或未接入"] = ("Read-only / unplugged", "読取専用/未接続", "읽기 전용/미연결"),
            ["主板风扇：检测到 FanControl / SpeedFan 冲突"] = ("Board fans: FanControl / SpeedFan conflict", "MBファン：他制御ソフトと競合", "보드 팬: FanControl / SpeedFan 충돌"),
            ["主板风扇检测需另装 PawnIO（可选）"] = ("Board fan scan requires PawnIO (optional)", "MBファン検出は PawnIO が必要（任意）", "보드 팬 스캔은 PawnIO 필요 (선택)"),
            ["主板风扇：授权管理员权限后可检测与调速"] = ("Board fans: click Scan as Admin to detect", "MBファン：管理者権限で検出・制御可", "보드 팬: 관리자 권한으로 스캔 가능"),
            ["主板风扇：正在检测 Super I/O 通道…"] = ("Board fans: scanning Super I/O…", "MBファン：Super I/O を検出中…", "보드 팬: Super I/O 스캔 중…"),
            ["能耗统计和显卡风扇监测无需安装驱动。"] = ("Power tracking & GPU fan reading need no driver.", "電力計測とGPUファン監視にドライバは不要です。", "전력 측정 및 GPU 팬 모니터링은 드라이버가 불필요합니다."),
            ["已自动识别显卡风扇，右上角可检测主板风扇。"] = ("GPU fans detected; use top-right to scan board.", "GPUファン検出済。右上からMBファン検出可能。", "GPU 팬 감지됨. 오른쪽 위에서 보드 팬 스캔 가능."),
            ["游戏 / 显卡高载策略"] = ("Game / High GPU Policy", "ゲーム / GPU高負荷時", "게임 / GPU 고부하 정책"),
            ["不自动交还"] = ("Keep Manual", "自動解除なし", "유지"),
            ["交还主板"] = ("Hand Back", "マザーへ戻す", "보드 반환"),
            ["退出后恢复"] = ("Auto Resume", "終了後復帰", "종료 후 복구"),
            ["已取消自动恢复，保持主板控制。"] = ("Auto-resume cancelled; keeping board control.", "自動復帰を解除しマザー制御を維持します。", "자동 복구 취소됨. 보드 제어를 유지합니다."),
            ["自动区分主板与显卡风扇 · 仅主板确认通道可调速"] = ("Board & GPU fans separated · Confirmed board fans only", "MB/GPUファンを自動判別 · 確認済みMBのみ制御可", "보드/GPU 팬 자동 구분 · 확인된 보드 채널만 제어"),
            ["检测到全屏 3D 游戏或显卡高载时按上方策略自动交还主板。"] = ("Hands back to BIOS on fullscreen 3D games or high GPU load.", "全画面3DゲームやGPU高負荷時に上の設定で制御を戻します。", "전체 화면 3D 게임·GPU 고부하 시 위 정책으로 반환합니다."),
            ["重命名"] = ("Rename", "名前変更", "이름변경"),
            ["调速方案预览"] = ("Fan Curve Preview", "制御カーブのプレビュー", "팬 곡선 미리보기"),
            ["温控曲线"] = ("Curve", "カーブ", "곡선"),
            ["固定比例"] = ("Fixed", "固定", "고정"),
            ["停转 0%"] = ("Stop 0%", "停止 0%", "정지 0%"),
            ["静音 25%"] = ("Quiet 25%", "静音 25%", "저소음 25%"),
            ["均衡 45%"] = ("Mid 45%", "標準 45%", "균형 45%"),
            ["全速"] = ("Max", "全速", "최대"),
            ["低温停转"] = ("0 RPM", "低温停止", "저온 정지"),
            ["静音"] = ("Quiet", "静音", "저소음"),
            ["均衡"] = ("Balanced", "バランス", "균형"),
            ["强冷"] = ("Cool", "強冷", "강냉"),
            ["上下调转速，左右拖橙色圆点调高温保护阈值"] = ("Drag vertically for duty, horizontally on orange dot for limit", "上下で回転比、橙の点を左右ドラッグで高温保護温度を調整", "세로로 속도, 주황 점 가로 드래그로 고온 보호 온도 조정"),
            ["自由拖动圆点：左右调触发温度，上下调占空比"] = ("Drag dots freely: X = temperature, Y = fan duty", "点をドラッグ：左右で温度、上下でデューティ比を調整", "점을 드래그: 가로=온도, 세로=팬 속도"),
            ["0% (停转)"] = ("0% (Stop)", "0% (停止)", "0% (정지)"),
            ["当前 {0} °C   ·   预览 {1}"] = ("Now {0} °C  ·  Preview {1}", "現在 {0} °C  ·  予測 {1}", "현재 {0} °C  ·  예상 {1}"),
            ["未读取 CPU 温度"] = ("No CPU temp", "CPU温度なし", "CPU 온도 없음"),
            ["占空比  0%（停转）"] = ("Duty  0% (Stop)", "デューティ 0%（停止）", "속도 0% (정지)"),
            ["目标占空比  {0}%"] = ("Target Duty  {0}%", "目標デューティ {0}%", "목표 속도 {0}%"),
            ["目标占空比 %（0 为停转）"] = ("Target Duty % (0 = Stop)", "目標デューティ %（0で停止）", "목표 속도 % (0 = 정지)"),
            ["高温保护阈值  {0} °C"] = ("Thermal Limit  {0} °C", "高温保護しきい値 {0} °C", "고온 보호 임계값 {0} °C"),
            ["高温保护温度 °C（达到后满速）"] = ("Thermal Limit °C (100% above)", "高温保護温度 °C（到達で全速）", "고온 보호 온도 °C (도달 시 최대)"),
            ["节点 1（低温起点）"] = ("Point 1 (Low)", "点 1（低温起点）", "포인트 1 (저온)"),
            ["节点 2（中载节点）"] = ("Point 2 (Mid)", "点 2（中負荷）", "포인트 2 (중부하)"),
            ["节点 3（高载节点）"] = ("Point 3 (High)", "点 3（高負荷）", "포인트 3 (고부하)"),
            ["节点 4（高温上限）"] = ("Point 4 (Max)", "点 4（高温上限）", "포인트 4 (고온)"),
            ["跟随 CPU 与 GPU 的较高温度，降速延迟 15 秒；点击上方节点可精确输入数值。"] = ("Tracks max(CPU, GPU) temp with 15s step-down delay; click points to edit.", "CPUとGPUの高い方の温度に追従（減速遅延15秒）。点をクリックで数値入力。", "CPU/GPU 중 높은 온도를 추적(감속 지연 15초). 포인트 클릭으로 직접 입력."),
            ["支持 30–{0} °C 与 0%–100% 设定（{1} °C 极限满速保护），请勿将水泵设为停转。"] = ("30–{0} °C & 0–100% ({1} °C failsafe 100%). Never set pumps to 0%.", "30–{0} °C / 0–100% 対応（{1} °C 強制全速）。ポンプを停止にしないでください。", "30–{0} °C 및 0–100% 지원 ({1} °C 강제 최대). 수랭 펌프는 정지 금지."),
            ["预览不会写入硬件。"] = ("Preview only — nothing written to hardware.", "プレビューのみ。ハードウェアへは書き込みません。", "미리보기 전용 — 하드웨어에 기록하지 않습니다."),
            ["需要有效转速和可调主板通道。"] = ("Requires valid RPM and writable board channel.", "有効なRPMと制御可能なマザー系統が必要です。", "유효한 RPM과 제어 가능한 보드 채널이 필요합니다."),
            ["未读到 CPU 温度，暂不可调速。"] = ("CPU temperature unavailable; control locked.", "CPU温度が読めないため制御できません。", "CPU 온도를 읽을 수 없어 제어할 수 없습니다."),
            ["自动模式下 PWM 不可见，接管后核对。"] = ("PWM hidden in BIOS auto mode; verify after apply.", "自動モードではPWM非表示。適用後に確認してください。", "자동 모드에서 PWM 미표시. 적용 후 확인하세요."),
            ["确认应用后生效。"] = ("Takes effect after confirmation.", "確認後に適用されます。", "확인 후 적용됩니다."),
            ["缺少独显功耗或温度读数，保持主板控制。"] = ("Missing dGPU power/temp; keeping board control.", "外部GPUの電力/温度不足のためマザー制御を維持。", "외장 GPU 전력/온도 누락으로 보드 제어를 유지합니다."),
            ["应用到所选主板通道"] = ("Apply to Selected Board Channel", "選択したマザー系統に適用", "선택한 보드 채널에 적용"),

            // GPU Fan Detail
            ["未提供"] = ("N/A", "未提供", "미제공"),
            ["低温智能停转"] = ("0 RPM idle stop", "低温スマート停止", "저온 스마트 정지"),
            ["实时转速回读"] = ("Live RPM", "リアルタイムRPM", "실시간 RPM"),
            ["仅提供占空比"] = ("Duty % only", "デューティのみ", "속도(%)만 제공"),
            ["0% 停转待命"] = ("0% standby", "0% 停止待機", "0% 정지 대기"),
            ["显卡 VBIOS 调节"] = ("GPU VBIOS control", "GPU VBIOS 制御", "GPU VBIOS 제어"),
            ["当前转速"] = ("Fan Speed", "現在の回転数", "현재 속도"),
            ["风扇占空比"] = ("Fan Duty", "デューティ比", "팬 속도(%)"),
            ["显卡温度"] = ("GPU Temp", "GPU 温度", "GPU 온도"),
            ["显卡功耗 {0} W"] = ("GPU {0} W", "GPU電力 {0} W", "GPU 전력 {0} W"),
            ["NVML 传感器"] = ("NVML sensor", "NVML センサー", "NVML 센서"),
            ["硬件识别与控制说明"] = ("Hardware & Safety Info", "ハードウェア識別と安全仕様", "하드웨어 식별 및 안전 안내"),
            ["通道归属：显卡风扇（通过 NVIDIA NVML 直接识别，无需管理员权限）"] = ("Channel: GPU fan (read via NVIDIA NVML, no admin required)", "種別：GPUファン（NVIDIA NVML で直接取得・管理者権限不要）", "채널: GPU 팬 (NVIDIA NVML 직접 읽기, 관리자 권한 불필요)"),
            ["显卡型号：{0}   ·   原始标识：{1} ({2})"] = ("GPU: {0}  ·  ID: {1} ({2})", "GPU：{0}  ·  識別子：{1} ({2})", "GPU: {0}  ·  원본 ID: {1} ({2})"),
            ["运行状态：当前核心温度较低，显卡固件已自动停转风扇（0 RPM 静音模式）。"] = ("Status: Low core temp — VBIOS stopped fans (0 RPM silent mode).", "状態：低温のためGPUファームウェアがファンを停止中（0 RPM）。", "상태: 온도가 낮아 GPU 펌웨어가 팬을 정지함 (0 RPM 무소음)."),
            ["运行状态：由显卡 VBIOS 按核心与显存热点温度自动平滑调速。"] = ("Status: Automatically controlled by GPU VBIOS thermal curve.", "状態：GPU VBIOS がコア・メモリ温度に応じて自動制御中。", "상태: GPU VBIOS가 코어 및 메모리 온도에 따라 자동 제어 중."),
            ["安全边界：自动区分显卡与主板通道，显卡风扇仅只读监测，不覆盖原生温控。"] = ("Safety: GPU fans are read-only; native VBIOS curve is never overridden.", "安全設計：GPUファンは読取専用で純正の温調を上書きしません。", "안전 경계: GPU 팬은 읽기 전용이며 기본 VBIOS 제어를 덮어쓰지 않습니다."),
            ["点击「重命名」可修改名称；调速机箱或 CPU 风扇请在左侧选择主板通道。"] = ("Click Rename to label; select a motherboard channel on the left to tune.", "「名前変更」でラベル編集可能。調速は左からマザー系統を選択。", "'이름변경'으로 라벨 수정 가능. 팬 제어는 왼쪽에서 보드 채널을 선택하세요."),

            // Apply Confirmation & FanHub Status Messages
            ["确认调速"] = ("Confirm Fan Control", "ファン制御の確認", "팬 제어 확인"),
            ["固定 0% 停转（≥{0} °C 拉满保护）"] = ("fixed 0% stop (100% at ≥{0} °C)", "固定 0% 停止（≥{0} °C で全速保護）", "고정 0% 정지 (≥{0} °C 최대 보호)"),
            ["固定 {0}%（≥{1} °C 拉满保护）"] = ("fixed {0}% (100% at ≥{1} °C)", "固定 {0}%（≥{1} °C で全速保護）", "고정 {0}% (≥{1} °C 최대 보호)"),
            ["低温停转曲线（≤{0} °C 停转）"] = ("0 RPM curve (stops ≤{0} °C)", "低温停止カーブ（≤{0} °C 停止）", "저온 정지 곡선 (≤{0} °C 정지)"),
            ["自定义温控曲线（{0}–{1} °C）"] = ("custom curve ({0}–{1} °C)", "カスタムカーブ（{0}–{1} °C）", "사용자 곡선 ({0}–{1} °C)"),
            ["\n注意：方案含 0% 停转，切勿用于水泵或唯一 CPU 散热扇；温度达 {0} °C 时会自动满速散热。\n"] =
                ("\nWarning: Includes 0% fan stop. Never use on a water pump or sole CPU cooler; failsafe 100% triggers at {0} °C.\n",
                 "\n注意：0%停止を含みます。水冷ポンプや唯一のCPUファンには使用しないでください（{0} °C で自動全速）。\n",
                 "\n주의: 0% 정지가 포함되어 있습니다. 수랭 펌프나 단일 CPU 쿨러에 사용하지 마세요 ({0} °C 도달 시 자동 최대).\n"),
            ["主板通道  ·  {0}  ·  {1}\n{2}\n\n本次使用{3}。请确认该编号对应普通风扇，勿用于水泵，并关闭其他控扇工具。{4}\n确定接管这个通道？"] =
                ("Board Channel · {0} · {1}\n{2}\n\nProfile: {3}. Verify this header is a standard fan (not a pump) and close other fan software.{4}\nTake control of this channel?",
                 "マザー系統 · {0} · {1}\n{2}\n\n設定：{3}。通常のファンであり水冷ポンプでないこと、他の制御ソフトを閉じたことを確認してください。{4}\nこの系統を制御しますか？",
                 "보드 채널 · {0} · {1}\n{2}\n\n설정: {3}. 일반 팬(펌프 제외)인지 확인하고 다른 팬 제어 앱을 종료하세요.{4}\n이 채널을 제어하시겠습니까?"),
            ["未能接管。请检查温度、转速、PWM 回读，以及是否有其他调速程序。"] = ("Failed to take control. Check temp, RPM, PWM readback, and conflicting tools.", "制御できませんでした。温度・RPM・PWM応答や他ソフトとの競合を確認してください。", "제어에 실패했습니다. 온도, RPM, PWM 응답 및 충돌 앱을 확인하세요."),
            ["正在检测主板通道…"] = ("Scanning motherboard channels…", "マザーボードの系統をスキャン中…", "메인보드 채널 스캔 중…"),
            ["恢复失败，请立即检查散热并重试交还主板。"] = ("Handback failed! Check cooling immediately and retry.", "制御戻し失敗。冷却を確認し再試行してください。", "반환 실패! 쿨링을 즉시 확인하고 재시도하세요."),
            ["采样中断，已请求交还主板。"] = ("Sampling stalled; handback requested.", "計測中断のためマザー制御へ戻しました。", "측정 중단으로 보드 반환을 요청했습니다."),
            ["采样中断，请重新确认风扇方案。"] = ("Sampling stalled; re-confirm fan profile.", "計測中断のため制御を解除しました。", "측정 중단됨. 팬 설정을 다시 확인하세요."),
            ["检测到冲突或驱动异常，已请求交还主板。"] = ("Conflict or driver issue; handback requested.", "競合またはドライバ異常のため制御を戻しました。", "충돌 또는 드라이버 오류로 반환을 요청했습니다."),
            ["请先完全退出 FanControl 或 SpeedFan。"] = ("Exit FanControl or SpeedFan completely first.", "FanControl / SpeedFan を完全に終了してください。", "FanControl 또는 SpeedFan을 완전히 종료하세요."),
            ["请以管理员身份运行后检测主板。"] = ("Run as Administrator to scan motherboard.", "管理者権限で実行してマザーボードを検出してください。", "메인보드 스캔은 관리자 권한으로 실행하세요."),
            ["未检测到 PawnIO 驱动。"] = ("PawnIO driver not detected.", "PawnIO ドライバが検出されません。", "PawnIO 드라이버가 감지되지 않았습니다."),
            ["只读检测中，尚未接管任何通道。"] = ("Read-only scan active; no channels controlled.", "読取専用スキャン中（制御なし）。", "읽기 전용 스캔 중 (제어 없음)."),
            ["未确认自动模式恢复，请检查散热与 BIOS 设置。"] = ("Auto-mode restore unconfirmed; check BIOS & cooling.", "自動モード復帰未確認。冷却とBIOSを確認してください。", "자동 모드 복구 미확인. 쿨링과 BIOS를 확인하세요."),
            ["独显读数中断，已请求交还主板，请重新确认方案。"] = ("dGPU reading lost; handed back to board.", "外部GPU読取中断のためマザー制御へ戻しました。", "외장 GPU 신호 중단으로 보드에 반환했습니다."),
            ["检测到全屏 3D 游戏"] = ("Fullscreen 3D game detected", "全画面3Dゲームを検出", "전체 화면 3D 게임 감지"),
            ["检测到显卡高负载"] = ("High GPU load detected", "GPU高負荷を検出", "GPU 고부하 감지"),
            ["{0}，已请求交还主板（低载 {1} 秒后恢复）。"] = ("{0}; handed back (resumes after {1}s calm).", "{0}。マザーへ戻しました（低負荷 {1} 秒後復帰）。", "{0}. 보드 반환됨 (저부하 {1}초 후 복구)."),
            ["{0}，已请求交还主板控制。"] = ("{0}; handed back to board control.", "{0}。マザー制御へ戻しました。", "{0}. 메인보드 제어로 반환됨."),
            ["读数异常或主板恢复未确认，已取消自动接管。"] = ("Invalid sensors or unconfirmed restore; auto-resume off.", "読取異常または復帰未確認のため自動復帰を解除。", "센서 이상 또는 복구 미확인으로 자동 복구 취소됨."),
            ["风扇反馈异常，已取消自动接管，请检查后重新应用。"] = ("Fan feedback invalid; auto-resume cancelled.", "ファン応答異常のため自動復帰を解除しました。", "팬 응답 이상으로 자동 복구가 취소되었습니다."),
            ["显卡已恢复低载，已自动恢复风扇方案。"] = ("GPU calm; fan profile automatically resumed.", "GPU低負荷を確認しファン制御を再開しました。", "GPU 저부하 확인. 팬 설정이 자동 복구되었습니다."),
            ["显卡已回落低载，{0} 秒后自动恢复风扇方案…"] = ("GPU calm; resuming fan profile in {0}s…", "GPU低負荷。あと {0} 秒で制御を再開…", "GPU 저부하. {0}초 후 팬 설정 자동 복구…"),
            ["游戏或显卡高载中，已交还主板（低载 {0} 秒后自动恢复）。"] = ("Gaming/high GPU; board control ({0}s calm to resume).", "高負荷中のためマザー制御中（低負荷 {0} 秒後復帰）。", "게임/고부하로 보드 제어 중 (저부하 {0}초 후 복구)."),
            ["部分转速信号缺失，将每分钟重新检测。"] = ("Some RPM signals missing; rescanning every minute.", "一部RPM信号が欠落。1分ごとに再検出します。", "일부 RPM 신호 누락. 매분 재스캔합니다."),
            ["已检测到转速信号 · 主板自动控制"] = ("RPM detected · Motherboard auto control", "RPM検出済 · マザーボード自動制御", "RPM 감지됨 · 메인보드 자동 제어"),
            ["转速、温度或 PWM 回读异常，已请求交还主板。"] = ("RPM, temp or PWM readback mismatch; handed back.", "RPM・温度・PWM異常のためマザー制御へ戻しました。", "RPM·온도·PWM 이상으로 보드에 반환했습니다."),
            ["硬件访问失败，已请求交还主板。{0}"] = ("Hardware access failed; handed back. {0}", "ハードウェア読取失敗のため制御を戻しました。{0}", "하드웨어 접근 실패로 보드에 반환됨. {0}"),
            ["已发送调速指令，持续校验转速和 PWM。"] = ("Control active; verifying RPM and PWM.", "制御適用中。RPMとPWMを継続確認しています。", "제어 적용됨. RPM 및 PWM을 계속 확인 중입니다."),
            ["已自动应用 {0} 路已保存的风扇方案。"] = ("Auto-applied {0} saved fan channel(s).", "保存済みの {0} 系統のファン設定を自動適用しました。", "저장된 {0}개 팬 채널 설정을 자동 적용했습니다."),
            ["启动自动应用"] = ("Auto-apply", "起動時自動適用", "시작 시 자동 적용"),
            ["开机或打开软件时自动应用上次接管的风扇方案（开启登录后静默启动可免 UAC 弹窗）"] =
                ("Auto-restore your last applied fan profile on boot, launch, or wake (enable silent auto-start for zero-UAC boot).",
                 "起動・復帰時に前回のファン制御を自動復元（ログイン時起動を有効にするとUACなしで自動適用）。",
                 "부팅·실행·절전 복귀 시 마지막 팬 제어를 자동 복구합니다 (로그인 자동 시작 시 UAC 없음)."),
            ["应用失败。{0}"] = ("Apply failed. {0}", "適用失敗。{0}", "적용 실패. {0}"),
            ["已请求恢复主板自动控制。"] = ("Motherboard auto control requested.", "マザーボード自動制御への復帰を要求しました。", "메인보드 자동 제어 복원을 요청했습니다."),
            ["系统已唤醒，请重新选择通道。"] = ("System resumed from sleep; re-select channel.", "スリープ復帰。再度系統を選択してください。", "절전에서 복귀함. 채널을 다시 선택하세요."),
            ["系统已唤醒，正在恢复风扇方案…"] = ("System resumed; restoring fan profile...", "スリープ復帰。ファン制御を復元しています…", "절전에서 복귀함. 팬 설정을 복구하는 중…"),
            ["采集异常，已请求恢复主板控制。"] = ("Sampling error; board control requested.", "計測エラーのためマザー制御へ戻しました。", "측정 오류로 메인보드 제어를 요청했습니다."),
            ["进入睡眠，已请求恢复主板控制。"] = ("Entering sleep; board control requested.", "スリープ移行のためマザー制御へ戻しました。", "절전 진입으로 메인보드 제어를 요청했습니다."),
            ["目标超出通道范围"] = ("Target out of channel range", "目標値が範囲外です", "목표값이 범위를 벗어났습니다"),
            ["今日电费"] = ("Today", "今日の電気代", "오늘 전기요금")
        };

        public static string T(string zh)
        {
            if (Current == Locale.Zh || string.IsNullOrEmpty(zh)) return zh;
            if (!Table.TryGetValue(zh, out var entry)) return zh;
            switch (Current)
            {
                case Locale.En: return entry.En;
                case Locale.Ja: return entry.Ja;
                case Locale.Ko: return entry.Ko;
                default: return zh;
            }
        }

        public static string F(string zh, params object[] args) => string.Format(T(zh), args);
    }
}
