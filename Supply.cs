using System;

namespace WattTray
{
    static class Supply
    {
        public static readonly int[] Presets = { 300, 350, 400, 450, 500, 550, 600, 650, 700, 750, 800, 850, 900, 1000, 1200, 1300, 1500, 1600 };
        public static readonly string[] Grades = { "白牌", "铜牌", "银牌", "金牌", "白金", "钛金" };
        public static readonly int[] LaptopPresets = { 30, 45, 65, 67, 90, 100, 120, 130, 135, 140, 170, 180, 200, 230, 240, 280, 300, 330 };
        public static readonly string[] LaptopGrades = { "普通标配", "高效原装", "氮化镓 GaN", "旗舰 EPR" };
        static readonly string[] LaptopShortGrades = { "标配", "高效", "GaN", "EPR" };

        // Desktop reference 850 W / 230 V Platinum measurements (source in README).
        static readonly double[] Output = { 17, 20, 40, 60, 85, 170, 255, 340, 425, 510, 595, 680, 765, 850 };
        static readonly double[] Efficiency = { 69.8, 72.3, 83.1, 87.8, 89.6, 93, 94, 94.3, 94.2, 94, 93.7, 93.3, 92.8, 92.3 };
        // 80 PLUS non-redundant thresholds at 20%, 50%, 100%. These are NOT measurements.
        static readonly int[,,] Thresholds ={
            {{82,85,82},{85,88,85},{87,90,87},{90,92,89},{92,94,90},{93,95,91}},
            {{80,80,80},{82,85,82},{85,88,85},{87,90,87},{90,92,89},{92,94,90}}
        };
        static readonly double[,,] Losses = MakeCurves();

        // Laptop external power supply (EPS) reference curves normalized by load ratio:
        // 0: Standard DoE Level VI silicon brick; 1: High-efficiency EU CoC v5 Tier 2 adapter;
        // 2: Modern GaN USB-C PD 3.0/3.1 adapter; 3: High-power 240–330 W PFC+LLC EPR GaN adapter.
        static readonly double[] LaptopLoads = { 0.05, 0.10, 0.20, 0.25, 0.50, 0.75, 1.00 };
        static readonly double[,] LaptopEff230 =
        {
            { 71.0, 79.5, 86.0, 87.6, 89.6, 89.2, 87.8 },
            { 75.5, 83.0, 88.5, 89.8, 91.4, 91.0, 89.6 },
            { 78.5, 85.5, 90.5, 91.6, 93.2, 92.8, 91.5 },
            { 80.5, 87.5, 92.2, 93.2, 94.6, 94.3, 93.2 }
        };
        // Typical 115 V mains efficiency penalty relative to 230 V across light-to-full loads.
        static readonly double[] LaptopDelta115 = { -1.0, -1.2, -1.4, -1.5, -1.8, -2.0, -2.2 };
        static readonly double[,,] LaptopLosses = MakeLaptopCurves();

        static double[,,] MakeCurves()
        {
            var result = new double[2, Grades.Length, Output.Length];
            for (int voltage = 0; voltage < 2; voltage++)
                for (int grade = 0; grade < Grades.Length; grade++)
                {
                    int Offset(int point) => Thresholds[voltage, grade, point] - Thresholds[0, 4, point];
                    for (int i = 0; i < Output.Length; i++)
                    {
                        double x = Output[i] / 850;
                        // Transfer the relative difference between grades to the reference shape.
                        // Under 20% load the first offset is an approximation, not a certification floor.
                        double shift = x <= .2 ? Offset(0) : x <= .5 ? Offset(0) + (Offset(1) - Offset(0)) * (x - .2) / .3 :
                            Offset(1) + (Offset(2) - Offset(1)) * (x - .5) / .5;
                        double efficiency = Efficiency[i] + shift;
                        if (grade == 5 && x == .1) efficiency = Math.Max(efficiency, 90);
                        result[voltage, grade, i] = Output[i] * (100 / efficiency - 1);
                    }
                }
            return result;
        }

        static double[,,] MakeLaptopCurves()
        {
            var result = new double[2, LaptopGrades.Length, LaptopLoads.Length];
            for (int voltage = 0; voltage < 2; voltage++)
                for (int grade = 0; grade < LaptopGrades.Length; grade++)
                    for (int i = 0; i < LaptopLoads.Length; i++)
                    {
                        double eff = LaptopEff230[grade, i] + (voltage == 1 ? LaptopDelta115[i] : 0);
                        result[voltage, grade, i] = LaptopLoads[i] * (100 / eff - 1);
                    }
            return result;
        }

        public static int[] PresetsFor(bool laptop) => laptop ? LaptopPresets : Presets;
        public static string[] GradesFor(bool laptop) => laptop ? LaptopGrades : Grades;
        public static int MinWatts(bool laptop) => laptop ? 20 : 300;
        public static int MaxWatts(bool laptop) => laptop ? 400 : 2500;
        public static double DefaultRated(bool laptop) => laptop ? 100 : 850;
        public static int DefaultGrade(bool laptop) => laptop ? 2 : 4;
        public static string GradeName(int grade, bool laptop)
        {
            var list = GradesFor(laptop);
            return L.T(list[grade >= 0 && grade < list.Length ? grade : DefaultGrade(laptop)]);
        }
        public static string ShortGradeName(int grade, bool laptop)
        {
            if (!laptop) return GradeName(grade, false);
            return L.T(LaptopShortGrades[grade >= 0 && grade < LaptopShortGrades.Length ? grade : DefaultGrade(true)]);
        }
        public static string[] LocalizedGrades(bool laptop)
        {
            var src = GradesFor(laptop);
            var dst = new string[src.Length];
            for (int i = 0; i < src.Length; i++) dst[i] = L.T(src[i]);
            return dst;
        }

        public static double Input(double dc, double rated, int grade = 4, bool use115 = false) =>
            Input(dc, rated, grade, use115, false);

        public static double Input(double dc, double rated, int grade, bool use115, bool laptop)
        {
            if (dc <= 0) return 0;
            if (laptop) return LaptopInput(dc, rated, grade, use115);
            if (grade < 0 || grade >= Grades.Length) grade = 4;
            double scale = Math.Max(1, rated) / 850;
            double w = dc / scale;
            double Loss(int i) => Losses[use115 ? 1 : 0, grade, i];
            if (w <= Output[0]) return dc * (1 + Loss(0) / Output[0]);
            for (int i = 1; i < Output.Length; i++)
            {
                if (w > Output[i]) continue;
                double t = (w - Output[i - 1]) / (Output[i] - Output[i - 1]);
                return dc + scale * ((1 - t) * Loss(i - 1) + t * Loss(i));
            }
            return dc * (1 + Loss(Output.Length - 1) / 850);
        }

        static double LaptopInput(double dc, double rated, int grade, bool use115)
        {
            if (grade < 0 || grade >= LaptopGrades.Length) grade = 2;
            double cap = Math.Max(1, rated);
            double x = dc / cap;
            double Loss(int i) => LaptopLosses[use115 ? 1 : 0, grade, i];
            if (x <= LaptopLoads[0]) return dc * (1 + Loss(0) / LaptopLoads[0]);
            for (int i = 1; i < LaptopLoads.Length; i++)
            {
                if (x > LaptopLoads[i]) continue;
                double t = (x - LaptopLoads[i - 1]) / (LaptopLoads[i] - LaptopLoads[i - 1]);
                return dc + cap * ((1 - t) * Loss(i - 1) + t * Loss(i));
            }
            return dc * (1 + Loss(LaptopLoads.Length - 1) / LaptopLoads[LaptopLoads.Length - 1]);
        }

        public const double StandbyEfficiency = .75;
    }
}
