using System;

namespace WattTray
{
    static class Supply
    {
        public static readonly int[] Presets = { 300, 350, 400, 450, 500, 550, 600, 650, 700, 750, 800, 850, 900, 1000, 1200, 1300, 1500, 1600 };
        public static readonly string[] Grades = { "白牌", "铜牌", "银牌", "金牌", "白金", "钛金" };
        // Reference 850 W / 230 V Platinum measurements (source in README).
        static readonly double[] Output = { 17, 20, 40, 60, 85, 170, 255, 340, 425, 510, 595, 680, 765, 850 };
        static readonly double[] Efficiency = { 69.8, 72.3, 83.1, 87.8, 89.6, 93, 94, 94.3, 94.2, 94, 93.7, 93.3, 92.8, 92.3 };
        // 80 PLUS non-redundant thresholds at 20%, 50%, 100%. These are NOT measurements.
        static readonly int[,,] Thresholds ={
            {{82,85,82},{85,88,85},{87,90,87},{90,92,89},{92,94,90},{93,95,91}},
            {{80,80,80},{82,85,82},{85,88,85},{87,90,87},{90,92,89},{92,94,90}}
        };
        static readonly double[,,] Losses = MakeCurves();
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
        public static double Input(double dc, double rated, int grade = 4, bool use115 = false)
        {
            if (dc <= 0) return 0;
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
        public const double StandbyEfficiency = .75;
    }
}
