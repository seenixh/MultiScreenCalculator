using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MultiScreenCalc.Core;
using MultiScreenCalc.Models;
using MultiScreenCalc.Services;
using MultiScreenCalc.ViewModels;
using E = MultiScreenCalc.Core.ExpressionEditor;

namespace MultiScreenCalc;

/// <summary>Run with: MultiScreenCalc.exe --selftest result.txt</summary>
internal static class SelfTest
{
    public static int Run(string outPath)
    {
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        CultureInfo.CurrentUICulture = CultureInfo.GetCultureInfo("en-US");
        var log = new StringBuilder();
        int pass = 0, fail = 0;

        void Check(string name, object? actual, object? expected)
        {
            string a = Convert.ToString(actual, CultureInfo.InvariantCulture) ?? "null";
            string x = Convert.ToString(expected, CultureInfo.InvariantCulture) ?? "null";
            if (a == x) pass++;
            else
            {
                fail++;
                log.AppendLine($"FAIL {name}: expected [{x}] got [{a}]");
            }
        }

        static void Keys2(MainViewModel m, string ks)
        {
            foreach (char c in ks) m.Press(MainWindow.MapChar(c) ?? throw new InvalidOperationException("key " + c));
        }

        static string Eval(string e) =>
            CalcEngine.TryEvaluate(CalcEngine.PrepareForEval(e), out var v, out var err)
                ? NumberFormatter.FormatResult(v, -1, false)
                : "ERR:" + err;

        try
        {
            // ---- Engine ----
            Check("add", Eval("965+285"), "1250");
            Check("decimals", Eval("785+365.32"), "1150.32");
            Check("precedence", Eval("2+3×4"), "14");
            Check("parens", Eval("(2+3)×4"), "20");
            Check("divide", Eval("10÷4"), "2.5");
            Check("exact decimal", Eval("0.1+0.2"), "0.3");
            Check("pct add", Eval("50+10%"), "55");
            Check("pct sub", Eval("50−10%"), "45");
            Check("pct mul", Eval("50×10%"), "5");
            Check("pct alone", Eval("10%"), "0.1");
            Check("pct neg", Eval("50+−10%"), "45");
            Check("tip", Eval("86.4+18%"), "101.952");
            Check("sqrt", Eval("√9"), "3");
            Check("sqrt group", Eval("√(16)+1"), "5");
            Check("sqrt 2", Eval("√2"), "1.414213562373");
            Check("square", Eval("3²"), "9");
            Check("neg square", Eval("−3²"), "-9");
            Check("paren neg square", Eval("(−3)²"), "9");
            Check("reciprocal", Eval("(1÷4)"), "0.25");
            Check("implicit paren", Eval("2(3)"), "6");
            Check("implicit sqrt", Eval("2√9"), "6");
            Check("div zero", Eval("5÷0"), "ERR:Cannot divide by zero");
            Check("sqrt neg", Eval("√(−4)"), "ERR:Invalid input");
            Check("third", Eval("1÷3×3"), "1");
            Check("two thirds", Eval("2÷3"), "0.666666666667");
            Check("mul neg", Eval("5×−3"), "-15");
            Check("trailing dot", Eval("5.+1"), "6");
            Check("overflow", Eval("99999999999999999999×99999999999999999999"), "ERR:Overflow");
            Check("prep trailing op", CalcEngine.PrepareForEval("965+"), "965");
            Check("prep open paren", CalcEngine.PrepareForEval("5×(3+"), "5×(3)");
            Check("prep only op", CalcEngine.PrepareForEval("√("), "");

            // ---- Editor ----
            Check("digit replaces 0", E.AppendDigit("0", '5'), "5");
            Check("digit after op 0", E.AppendDigit("5+0", '3'), "5+3");
            Check("digit after paren", E.AppendDigit("(2)", '3'), "(2)×3");
            Check("dot empty", E.AppendDecimal(""), "0.");
            Check("dot twice", E.AppendDecimal("5."), "5.");
            Check("dot after op", E.AppendDecimal("5+"), "5+0.");
            Check("op replace", E.AppendOperator("5+", '×'), "5×");
            Check("op neg", E.AppendOperator("5×", '−'), "5×−");
            Check("op replace neg", E.AppendOperator("5×−", '+'), "5+");
            Check("op empty", E.AppendOperator("", '+'), "0+");
            Check("op empty minus", E.AppendOperator("", '−'), "−");
            Check("op after (", E.AppendOperator("(", '×'), "(");
            Check("negate", E.Negate("5"), "(−5)");
            Check("negate back", E.Negate("(−5)"), "5");
            Check("negate binary", E.Negate("5−3"), "5−(−3)");
            Check("negate leading", E.Negate("−5"), "5");
            Check("negate empty", E.Negate(""), "−");
            Check("square last", E.Square("2+3"), "2+3²");
            Check("square group", E.Square("(2+3)"), "(2+3)²");
            Check("square sqrt", E.Square("√9"), "(√9)²");
            Check("sqrt num", E.SquareRoot("16"), "√16");
            Check("sqrt prefix", E.SquareRoot("2+"), "2+√");
            Check("recip", E.Reciprocal("4"), "(1÷4)");
            Check("recip div", Eval(E.Reciprocal("2÷9")), "18");
            Check("close paren", E.CloseParen("(5"), "(5)");
            Check("close paren none", E.CloseParen("5"), "5");
            Check("open paren mult", E.OpenParen("5"), "5×(");
            Check("CE", E.ClearEntry("12+345"), "12+");
            Check("as operand", E.AsOperand("965+285"), "(965+285)");
            Check("as operand single", E.AsOperand("(1÷4)"), "(1÷4)");
            Check("insert after op", E.InsertValue("100+", 1250m), "100+1250");
            Check("insert replace", E.InsertValue("100", 5m), "5");
            Check("insert neg", E.InsertValue("2×", -3m), "2×(−3)");
            Check("insert after paren", E.InsertValue("(2)", 3m), "(2)×3");
            Check("paste", E.SanitizePaste("$1,234.50 * 2", CultureInfo.CurrentCulture), "1234.50×2");
            Check("format expr", NumberFormatter.FormatExpression("1250.5+3000", true), "1,250.5+3,000");
            Check("format 2dp", NumberFormatter.FormatResult(1250m, 2, true), "1,250.00");
            Check("format auto", NumberFormatter.FormatResult(1250.5m, -1, true), "1,250.5");
            Check("format neg zero", NumberFormatter.FormatResult(-0.001m, 2, true), "0.00");
            Check("plain neg", NumberFormatter.ToPlain(-12.5m), "−12.5");

            // ---- View model flow (mirrors the video) ----
            var vm = new MainViewModel(new AppSettings());
            void Keys(string ks) { foreach (char c in ks) vm.Press(MainWindow.MapChar(c) ?? throw new InvalidOperationException("key " + c)); }
            Keys("965+285");
            Check("live preview", vm.Active.ResultText, "1,250.00");
            Check("expr text", vm.Active.ExpressionText, "965+285");
            Keys("=");
            Check("new screen on =", vm.Screens.Count, 2);
            Check("active moved", vm.Screens.IndexOf(vm.Active), 1);
            Check("s1 result", vm.Screens[0].ResultText, "1,250.00");
            Check("s1 expr", vm.Screens[0].ExpressionText, "965+285 =");
            Check("s1 history", vm.Screens[0].History.Count, 1);
            Check("s2 name", vm.Screens[1].Name, "Screen 2");
            Keys("350+65=785+365.32=");
            Check("4 screens", vm.Screens.Count, 4);
            Check("s3", vm.Screens[2].ResultText, "1,150.32");
            Check("total", vm.TotalText, "2,815.32");

            // continue after "=" on an earlier screen
            vm.SelectIndex(0);
            Keys("×2");
            Check("continue wrap", vm.Active.Expression, "(965+285)×2");
            Check("continue value", vm.Active.ResultText, "2,500.00");
            Keys("=");
            Check("no new screen when not last", vm.Screens.Count, 4);
            Keys("5");
            Check("digit starts fresh", vm.Active.Expression, "5");

            // undo / redo
            vm.Undo();
            Check("undo digit", vm.Active.Expression, "(965+285)×2");
            vm.Redo();
            Check("redo digit", vm.Active.Expression, "5");

            // rename, color, move, delete, undo
            vm.Rename(vm.Screens[1], "Groceries");
            Check("rename", vm.Screens[1].Name, "Groceries");
            vm.SetColor(vm.Screens[1], "#1f8a4c");
            Check("color", vm.Screens[1].ColorHex, "#1F8A4C");
            var g = vm.Screens[1];
            vm.Move(g, -1);
            Check("move up", vm.Screens.IndexOf(g), 0);
            vm.Delete(g);
            Check("delete", vm.Screens.Any(x => x.Name == "Groceries"), false);
            vm.Undo();
            Check("undo delete", vm.Screens[0].Name, "Groceries");
            Check("undo keeps color", vm.Screens[0].ColorHex, "#1F8A4C");

            // memory
            vm.SelectIndex(0);
            vm.Press("MS");
            Check("memory", vm.MemoryText, "415.00");
            vm.SelectIndex(3);
            vm.Press("C");
            vm.Press("MR");
            Check("memory recall", vm.Active.Expression, "415");

            // insert from another screen + total insert
            vm.Press("+");
            vm.InsertFromScreen(vm.Screens[0]);
            Check("insert screen", vm.Active.Expression, "415+415");

            // exclusion from total
            decimal before = vm.TotalValue;
            vm.ToggleInclude(vm.Screens[0]);
            Check("exclude total", vm.TotalValue, before - 415m);

            // state round trip
            var json = System.Text.Json.JsonSerializer.Serialize(vm.ToState());
            var vm2 = new MainViewModel(new AppSettings());
            vm2.LoadSession(System.Text.Json.JsonSerializer.Deserialize<SessionState>(json)!, false);
            Check("roundtrip count", vm2.Screens.Count, vm.Screens.Count);
            Check("roundtrip name", vm2.Screens[0].Name, "Groceries");
            Check("roundtrip total", vm2.TotalText, vm.TotalText);
            Check("roundtrip active", vm2.Screens.IndexOf(vm2.Active), vm.Screens.IndexOf(vm.Active));

            // settings
            vm.SetDecimalPlaces(-1);
            Check("auto decimals", vm.Screens[2].ResultText, "1,150.32");
            vm.SetNewScreenOnEquals(false);
            vm.SelectIndex(vm.Screens.Count - 1);
            int count = vm.Screens.Count;
            vm.Press("C");
            Keys("1+1=");
            Check("no auto screen", vm.Screens.Count, count);

            // unary keys after "=" apply to the whole calculation
            Keys("q");
            Check("square after =", vm.Active.Expression, "(1+1)²");
            Check("square after = value", vm.Active.Value, 4m);

            // ---- Tape ----
            var split = TapeBuilder.Split("965+285×−3");
            Check("tape split count", split.Count, 3);
            Check("tape split op", split[1].Op, '×');
            Check("tape split neg", split[2].Operand, "−3");
            Check("tape split parens", TapeBuilder.Split("(2+3)×4").Count, 2);
            Check("tape split unary start", TapeBuilder.Split("−5+3")[0].Operand, "−5");
            var tvm = new MainViewModel(new AppSettings { TapeSide = "Right" });
            foreach (char c in "965+285=") tvm.Press(MainWindow.MapChar(c)!);
            tvm.SelectIndex(0);
            var lines = tvm.TapeLines;
            Check("tape lines", string.Join("|", lines.Select(l => $"{l.Kind}:{l.Text}:{l.Op}")),
                  "Operand:965.00:+|Operand:285.00:=|Total:1,250.00:");
            Keys2(tvm, "+5");
            Check("tape live", tvm.TapeLines.Count(l => l.Live), 4);
            Check("tape hidden when off", new MainViewModel(new AppSettings()).TapeLines.Count, 0);
            Check("tape text", TapeBuilder.ToText(lines).Replace("\r", ""), "  965.00 +\n  285.00 =\n----------\n1,250.00");
            tvm.SetTapeFontSize(18);
            Check("tape font", tvm.TapeFontSize, 18.0);
            tvm.SetTapeTextColor("#ffe08a");
            Check("tape color", tvm.Settings.TapeTextColor, "#FFE08A");
            tvm.SetTapeTextColor(null);
            Check("tape color default", ((System.Windows.Media.SolidColorBrush)tvm.TapeTextBrush).Color.ToString(), "#FFFFFFFF");

            // ---- Keypad layout ----
            var layout = KeypadLayout.Normalize(null);
            Check("layout default", KeypadLayout.IsDefault(layout), true);
            Check("layout swap", KeypadLayout.Swap(layout, "=", "+"), true);
            Check("layout swapped", $"{layout[26]} {layout[30]}", "= +");
            Check("layout kept", KeypadLayout.Normalize(layout.ToList())[26], "=");
            Check("layout bad reset", KeypadLayout.IsDefault(KeypadLayout.Normalize(new[] { "1", "2" })), true);
            Check("layout dup reset", KeypadLayout.IsDefault(KeypadLayout.Normalize(Enumerable.Repeat("1", 31).ToList())), true);
            Check("layout unknown swap", KeypadLayout.Swap(layout, "=", "nope"), false);

            // ---- Screen text colors ----
            var cvm = new MainViewModel(new AppSettings());
            var cs = cvm.Active;
            cvm.SetDigitsColor(cs, "#ff6b6b");
            cvm.SetNameColor(cs, "#ffe08a");
            Check("digits color", ((System.Windows.Media.SolidColorBrush)cs.DigitsBrush).Color.ToString(), "#FFFF6B6B");
            Check("name color", ((System.Windows.Media.SolidColorBrush)cs.NameBrush).Color.ToString(), "#FFFFE08A");
            var cjson = System.Text.Json.JsonSerializer.Serialize(cvm.ToState());
            var cvm2 = new MainViewModel(new AppSettings());
            cvm2.LoadSession(System.Text.Json.JsonSerializer.Deserialize<SessionState>(cjson)!, false);
            Check("colors roundtrip", $"{cvm2.Active.DigitsColor} {cvm2.Active.NameColor}", "#FF6B6B #FFE08A");
            cvm.ResetScreenColors(cs);
            Check("colors reset", cs.HasCustomColors, false);
            cvm.Undo();
            Check("colors reset undo", cvm.Active.DigitsColor, "#FF6B6B");

            // ---- Scientific engine ----
            static string Sci(string e, AngleMode mode = AngleMode.Deg)
            {
                var r = CalcEngine.Evaluate(CalcEngine.PrepareForEval(e), mode);
                if (!r.Ok) return "ERR:" + r.Error;
                return r.Exact is decimal d ? NumberFormatter.FormatResult(d, -1, false) : "W:" + NumberFormatter.FormatScientific(r.Approx, -1);
            }
            Check("sin30", Sci("sin(30)"), "0.5");
            Check("cos90", Sci("cos(90)"), "0");
            Check("tan45", Sci("tan(45)"), "1");
            Check("tan90", Sci("tan(90)"), "ERR:Invalid input");
            Check("sin-90", Sci("sin(−90)"), "-1");
            Check("asin1", Sci("asin(1)"), "90");
            Check("acos0.5", Sci("acos(0.5)"), "60");
            Check("rad sin pi", Sci("sin(π)", AngleMode.Rad), "0");
            Check("rad cos pi", Sci("cos(π)", AngleMode.Rad), "-1");
            Check("grad sin100", Sci("sin(100)", AngleMode.Grad), "1");
            Check("sinh0", Sci("sinh(0)"), "0");
            Check("cosh0", Sci("cosh(0)"), "1");
            Check("sec60", Sci("sec(60)"), "2");
            Check("csc0", Sci("csc(0)"), "ERR:Invalid input");
            Check("ln e", Sci("ln(ℯ)"), "1");
            Check("log1000", Sci("log(1000)"), "3");
            Check("log0", Sci("log(0)"), "ERR:Invalid input");
            Check("pow", Sci("2^10"), "1024");
            Check("pow neg exp", Sci("2^−1"), "0.5");
            Check("pow right assoc", Sci("2^3^2"), "512");
            Check("pow unary", Sci("−2^2"), "-4");
            Check("pow frac", Sci("4^0.5"), "2");
            Check("pow neg base frac", Sci("(−8)^0.5"), "ERR:Invalid input");
            Check("yroot", Sci("8ʸ3"), "2");
            Check("yroot neg odd", Sci("(−8)ʸ3"), "-2");
            Check("cbrt", Sci("∛27"), "3");
            Check("cube", Sci("3³"), "27");
            Check("fact", Sci("5!"), "120");
            Check("fact0", Sci("0!"), "1");
            Check("fact frac", Sci("2.5!"), "ERR:Invalid input");
            Check("fact big wide", Sci("30!"), "W:2.65252859812191e+32");
            Check("fact huge", Sci("171!"), "ERR:Overflow");
            Check("mod", Sci("10⨸3"), "1");
            Check("mod zero", Sci("10⨸0"), "ERR:Cannot divide by zero");
            Check("logbase", Sci("1000ℓ10"), "3");
            Check("abs", Sci("abs(−5)"), "5");
            Check("floor", Sci("floor(2.7)"), "2");
            Check("ceil", Sci("ceil(2.1)"), "3");
            Check("exp notation", Sci("2×10^3"), "2000");
            Check("pi", Sci("π"), "3.14159265359");
            Check("implicit pi", Sci("2π"), "6.28318530718");
            Check("wide product", Sci("99999999999999999999×99999999999999999999"), "W:1e+40");
            Check("decimal still exact", Sci("0.1+0.2"), "0.3");
            Check("prep fn", CalcEngine.PrepareForEval("2+sin("), "2");
            Check("ed fn wrap", E.InsertFunction("30", "sin"), "sin(30)");
            Check("ed fn start", E.InsertFunction("2+", "sin"), "2+sin(");
            Check("ed fn group", E.InsertFunction("(1+2)", "log"), "log(1+2)");
            Check("ed back fn", E.Backspace("2+sin("), "2+");
            Check("ed pow10", E.PowerOf("3", "10"), "10^3");
            Check("ed pow10 start", E.PowerOf("2+", "10"), "2+10^");
            Check("ed exp", E.AppendExp("2"), "2×10^");
            Check("ed const", E.AppendConstant("2", 'π'), "2×π");
            Check("ed digit after const", E.AppendDigit("π", '2'), "π×2");
            Check("ed fact", E.Factorial("5"), "5!");
            Check("ed negate fn", E.Negate("sin(30)"), "(−sin(30))");
            Check("ed pow neg", E.AppendOperator("2^", '−'), "2^−");
            Check("ed operand fn", E.LastOperandStart("2+sin(30)"), 2);
            Check("fmt fn", NumberFormatter.FormatExpression("asin(1)+8ʸ3", true), "sin⁻¹(1)+8 yroot 3");
            Check("fmt sci", NumberFormatter.FormatResult(1250m, -1, true, scientific: true), "1.25e+3");
            Check("fmt sci 2dp", NumberFormatter.FormatScientific(1250, 2), "1.25e+3");
            var svm = new MainViewModel(new AppSettings { NewScreenOnEquals = false });
            foreach (var k in new[] { "3", "0", "sin" }) svm.Press(k);
            Check("vm sin key", svm.Active.Expression, "sin(30)");
            Check("vm sin value", svm.Active.ResultText, "0.50");
            svm.SetAngleMode(AngleMode.Rad);
            Check("vm angle recalcs", svm.Active.ResultText, "-0.99");
            svm.SetAngleMode(AngleMode.Deg);
            svm.Press("C");
            foreach (var k in new[] { "3", "0", "fact", "=" }) svm.Press(k);
            Check("vm wide result", svm.Active.ResultText, "2.65e+32");
            Check("vm wide history", svm.Active.History[^1].Approx.HasValue, true);
            Check("vm wide total", svm.TotalIsWide, true);
            svm.Press("C");
            foreach (var k in new[] { "1", "2", "5", "0" }) svm.Press(k);
            svm.SetScientificNotation(true);
            Check("F-E ignored in standard", svm.Active.ResultText, "1,250.00");
            svm.SetMode("Scientific");
            Check("F-E in scientific", svm.Active.ResultText, "1.25e+3");
            svm.SetMode("Standard");
            Check("F-E off again in standard", svm.Active.ResultText, "1,250.00");

            // ---- Programmer engine ----
            static string P(string e, int bits = 64, ShiftKind shift = ShiftKind.Arithmetic) =>
                ProgrammerEngine.Evaluate(e, bits, shift).ToString(CultureInfo.InvariantCulture);
            Check("prog add", P("255+1"), "256");
            Check("prog int div", P("7÷2"), "3");
            Check("prog int div neg", P("−7÷2"), "-3");
            Check("prog mod", P("7⨸3"), "1");
            Check("prog and", P("12∧10"), "8");
            Check("prog or", P("12∨10"), "14");
            Check("prog xor", P("12⊕10"), "6");
            Check("prog nand", P("12⊼10", 8), "-9");
            Check("prog nor", P("12⊽10", 8), "-15");
            Check("prog not", P("not(0)", 8), "-1");
            Check("prog lsh", P("1«4"), "16");
            Check("prog rsh arith", P("−16»2", 8), "-4");
            Check("prog rsh logical", P("−16»2", 8, ShiftKind.Logical), "60");
            Check("prog rotate left", P("128«1", 8, ShiftKind.Rotate), "1");
            Check("prog rotate right", P("1»1", 8, ShiftKind.Rotate), "-128");
            Check("prog byte wrap", P("127+1", 8), "-128");
            Check("prog word wrap", P("65535+1", 16), "0");
            Check("prog precedence", P("1+2×3∧7"), "7");
            Check("prog shift precedence", P("1+1«2"), "8");
            Check("prog div zero", Sci("7÷0"), "ERR:Cannot divide by zero");
            Check("fmt hex neg byte", ProgrammerEngine.Format(-1, 16, 8, true), "FF");
            Check("fmt hex qword neg", ProgrammerEngine.Format(-1, 16, 64, true), "FFFF FFFF FFFF FFFF");
            Check("fmt bin", ProgrammerEngine.Format(10, 2, 64, true), "1010");
            Check("fmt bin group", ProgrammerEngine.Format(255, 2, 64, true), "1111 1111");
            Check("fmt oct", ProgrammerEngine.Format(8, 8, 64, false), "10");
            Check("fmt dec neg", ProgrammerEngine.Format(-5, 10, 8, false), "-5");
            Check("ed digit hex", E.AppendDigitInBase("1", 15, 16, 64), "31");
            Check("ed digit hex after op", E.AppendDigitInBase("31+", 10, 16, 64), "31+10");
            Check("ed digit overflow", E.AppendDigitInBase("255", 1, 16, 8), "255");
            Check("ed back hex", E.BackspaceInBase("31", 16), "1");
            Check("ed back hex last", E.BackspaceInBase("12+1", 16), "12+");
            Check("fmt expr hex", NumberFormatter.FormatExpression("255∧15", true, 16), "FF AND F");
            var pvm = new MainViewModel(new AppSettings { Mode = "Programmer", ProgrammerBase = 16 });
            foreach (var k in new[] { "xF", "xF", "and", "xF" }) pvm.Press(k);
            Check("vm prog expr", pvm.Active.ExpressionText, "FF AND F");
            Check("vm prog result hex", pvm.Active.ResultText, "F");
            Check("vm prog panel", $"{pvm.HexText}|{pvm.DecText}|{pvm.OctText}|{pvm.BinText}", "F|15|17|1111");
            pvm.SetProgrammerBase(2);
            Check("vm prog base switch", pvm.Active.ExpressionText, "11111111 AND 1111");
            pvm.Press("7");
            Check("vm prog digit ignored in bin", pvm.Active.Expression, "255∧15");
            pvm.SetMode("Standard");
            Check("vm prog expr in standard", pvm.Active.ResultText, "15.00");
            pvm.SetMode("Programmer");
            pvm.Press("C");
            foreach (var k in new[] { "1", "0", "1", "+", "1" }) pvm.Press(k);
            pvm.CycleWordSize(); pvm.CycleWordSize(); pvm.CycleWordSize(); // → BYTE
            Check("vm word size", pvm.WordSizeText, "BYTE");
            Check("vm prog bin result", pvm.Active.ResultText, "110");
            CalcEngine.Programmer = false; CalcEngine.WordBits = 64; CalcEngine.Shift = ShiftKind.Arithmetic;

            // ---- Date calculation ----
            var d1 = DateCalc.Between(new DateTime(2024, 1, 31), new DateTime(2024, 3, 1));
            Check("date diff months", DateCalc.Describe(d1), "1 month, 1 day");
            Check("date diff total", d1.TotalDays, 30);
            var d2 = DateCalc.Between(new DateTime(2021, 2, 28), new DateTime(2020, 2, 29));
            Check("date diff swapped leap", DateCalc.Describe(d2), "1 year"); // Feb 28 is the anniversary of Feb 29 in a non-leap year
            Check("date diff swapped total", d2.TotalDays, 365);
            Check("vm prog C clears", new Func<string>(() =>
            {
                var cv = new MainViewModel(new AppSettings { Mode = "Programmer", ProgrammerBase = 16 });
                foreach (var k in new[] { "xA", "C", "1" }) cv.Press(k);
                CalcEngine.Programmer = false;
                return cv.Active.Expression;
            })(), "1");
            Check("date diff year", DateCalc.Describe(DateCalc.Between(new DateTime(2025, 6, 15), new DateTime(2026, 6, 15))), "1 year");
            Check("date same", DateCalc.Describe(DateCalc.Between(DateTime.Today, DateTime.Today)), "Same dates");
            Check("date weeks", DateCalc.Describe(DateCalc.Between(new DateTime(2026, 1, 1), new DateTime(2026, 1, 18))), "2 weeks, 3 days");
            Check("date add month end", DateCalc.Add(new DateTime(2026, 1, 31), 0, 1, 0, false)?.ToString("yyyy-MM-dd"), "2026-02-28");
            Check("date subtract", DateCalc.Add(new DateTime(2026, 3, 1), 1, 0, 1, true)?.ToString("yyyy-MM-dd"), "2025-02-28");
            Check("date out of range", DateCalc.Add(new DateTime(9999, 12, 1), 1, 0, 0, false), null);

            // ---- Time calculation ----
            static string T(string e, decimal unit = 60m)
            {
                try
                {
                    var (v, dur) = TimeEngine.Evaluate(e, unit);
                    return v.ToString("0.######", CultureInfo.InvariantCulture) + (dur ? " s" : "");
                }
                catch (CalcException ex) { return "ERR:" + ex.Message; }
                catch (DivideByZeroException) { return "ERR:div0"; }
            }
            Check("time add clocks", T("1:30+0:45:30"), "8130 s");
            Check("time plain in unit", T("1:30+15"), "6300 s");
            Check("time plain in hours", T("1:30+1", 3600m), "9000 s");
            Check("time times", T("1:30×2"), "10800 s");
            Check("time ratio", T("1:30÷0:15"), "6");
            Check("time divide", T("1:30÷4"), "1350 s");
            Check("time percent", T("1:30+10%"), "5940 s");
            Check("time units", T("1ʰ30ᵐ15ˢ250ₘ"), "5415.25 s");
            Check("time unit continuation", T("1ʰ30"), "5400 s");
            Check("time unit continuation 2", T("1ʰ30ᵐ15ˢ250"), "5415.25 s");
            Check("time unit group", T("(1+2)ʰ"), "10800 s");
            Check("time negative", T("0:15−1:00"), "-2700 s");
            Check("time mod", T("1:40⨸0:30"), "600 s");
            Check("time two times", T("1:30×1:30"), "ERR:Can't multiply two times");
            Check("time by a time", T("2÷1:30"), "ERR:Can't divide by a time");
            Check("time div zero", T("1:30÷0"), "ERR:div0");
            Check("time not available", T("√1:30"), "ERR:Not available for times");
            Check("time literal minutes", TimeEngine.ParseLiteral(":30"), 1800m);
            Check("time literal fraction", TimeEngine.ParseLiteral("0:00:01.5"), 1.5m);
            Check("time literal bad", T("1:2:3:4"), "ERR:Invalid time");
            Check("fmt duration", TimeEngine.FormatDuration(8130.25m, false), "2:15:30.250");
            Check("fmt duration whole", TimeEngine.FormatDuration(5400m, false), "1:30:00");
            Check("fmt duration negative", TimeEngine.FormatDuration(-90m, false), "−0:01:30");
            Check("fmt duration grouping", TimeEngine.FormatDuration(36_000_000m, true), "10,000:00:00");
            Check("fmt duration rounds ms", TimeEngine.FormatDuration(0.0004m, false), "0:00:00");
            Check("time to literal", TimeEngine.ToLiteral(8130.25m), "2:15:30.25");
            Check("time to literal pad", TimeEngine.ToLiteral(65m), "0:01:05");
            Check("time to literal negative", TimeEngine.ToLiteral(-300m), "−0:05:00");
            Check("time now literal", TimeEngine.NowLiteral(new DateTime(2026, 1, 1, 14, 5, 9)), "14:05:09");
            Check("ed colon empty", E.AppendColon(""), "0:");
            Check("ed colon second", E.AppendColon("1:30"), "1:30:");
            Check("ed colon third", E.AppendColon("1:30:00"), "1:30:00");
            Check("ed colon twice", E.AppendColon("1:"), "1:");
            Check("ed colon after dot", E.AppendColon("1.5"), "1.5");
            Check("ed unit", E.AppendUnit("1", TimeEngine.Hours), "1ʰ");
            Check("ed unit replace", E.AppendUnit("1ʰ", TimeEngine.Minutes), "1ᵐ");
            Check("ed unit after clock", E.AppendUnit("1:30", TimeEngine.Hours), "1:30");
            Check("ed unit after group", E.AppendUnit("(1+2)", TimeEngine.Hours), "(1+2)ʰ");
            Check("ed unit then digit", E.AppendDigit("1ʰ", '3'), "1ʰ3");
            Check("fmt expr units", NumberFormatter.FormatExpression("1ʰ30ᵐ+1234", true), "1 h 30 min+1,234");
            Check("fmt expr clock", NumberFormatter.FormatExpression("1234:05:30.5", true), "1234:05:30.5");
            Check("prep trailing colon", CalcEngine.PrepareForEval("1:"), "1:00");
            Check("std mode times", Eval("1:30×2"), "10800");
            var timeVm = new MainViewModel(new AppSettings { Mode = "Time", TimeUnit = "Minutes" });
            foreach (var k in new[] { "9", "0" }) timeVm.Press(k);
            Check("vm time plain is minutes", timeVm.Active.ResultText, "1:30:00");
            Check("vm time readouts", $"{timeVm.HoursText}|{timeVm.MinutesText}|{timeVm.SecondsText}|{timeVm.MillisecondsText}", "1.5|90|5,400|5,400,000");
            timeVm.SetTimeUnit("Hours");
            Check("vm time unit switch", timeVm.Active.ResultText, "90:00:00");
            timeVm.SetTimeUnit("Minutes");
            timeVm.Press("C");
            foreach (var k in new[] { "1", "uh", "3", "0", "+", "1", "5" }) timeVm.Press(k);
            Check("vm time unit keys expr", timeVm.Active.ExpressionText, "1 h 30+15");
            Check("vm time unit keys", timeVm.Active.ResultText, "1:45:00");
            timeVm.Press("C");
            foreach (var k in new[] { "1", ":", "3", "0", "÷", "0", ":", "1", "5" }) timeVm.Press(k);
            Check("vm time ratio", timeVm.Active.ResultText, "6");
            Check("vm time ratio readouts", timeVm.HoursText, "—");
            Check("vm time ratio not in total", timeVm.TotalText, "0:00:00");
            timeVm.Press("C");
            foreach (var k in new[] { "1", ":", "3", "0", "=" }) timeVm.Press(k);
            Check("vm time history", timeVm.FormatStored("1:30", 5400m), "1:30:00");
            Check("vm time total", timeVm.TotalText, "1:30:00");
            timeVm.SetMode("Standard");
            Check("vm time expr in standard", timeVm.Screens[0].ResultText, "5,400.00");
            CalcEngine.Time = false; CalcEngine.TimeUnitSeconds = 60m;

            // ---- Graphing ----
            const char X = CalcEngine.VarX;
            Check("graph square", CalcEngine.EvaluateAt($"{X}²", 3, AngleMode.Rad), 9.0);
            Check("graph implicit", CalcEngine.EvaluateAt($"2{X}+1", 4, AngleMode.Rad), 9.0);
            Check("graph sin rad", Math.Round(CalcEngine.EvaluateAt($"sin({X})", Math.PI / 2, AngleMode.Rad), 9), 1.0);
            Check("graph sin deg", Math.Round(CalcEngine.EvaluateAt($"sin({X})", 90, AngleMode.Deg), 9), 1.0);
            Check("graph sqrt domain", double.IsNaN(CalcEngine.EvaluateAt($"√{X}", -1, AngleMode.Rad)), true);
            Check("graph div zero", double.IsFinite(CalcEngine.EvaluateAt($"1÷{X}", 0, AngleMode.Rad)), false);
            Check("graph log domain", double.IsNaN(CalcEngine.EvaluateAt($"ln({X})", -2, AngleMode.Rad)), true);
            Check("graph check ok", CalcEngine.CheckFunction($"{X}²+2{X}", AngleMode.Rad), null);
            Check("graph check incomplete", CalcEngine.CheckFunction($"{X}+", AngleMode.Rad) != null, true);
            Check("graph check time", CalcEngine.CheckFunction($"{X}+1:30", AngleMode.Rad) != null, true);
            Check("graph x outside graphing", Eval($"{X}+1"), "ERR:Graph it in Graphing mode");
            Check("ed variable", E.AppendVariable("2"), $"2{X}");
            Check("fmt expr x", NumberFormatter.FormatExpression($"2{X}²", true), "2x²");
            Check("graph nice step", MultiScreenCalc.Controls.GraphView.NiceStep(80 / 22.0), 5.0);
            Check("graph nice step small", MultiScreenCalc.Controls.GraphView.NiceStep(0.13), 0.2);
            Check("graph nice step exact", MultiScreenCalc.Controls.GraphView.NiceStep(1), 1.0);
            Check("graph tick", MultiScreenCalc.Controls.GraphView.Tick(0.5, 0.5), "0.5");
            Check("graph tick whole", MultiScreenCalc.Controls.GraphView.Tick(10, 5), "10");
            Check("graph value", MultiScreenCalc.Controls.GraphView.Value(-2.5), "−2.5");
            var gvm = new MainViewModel(new AppSettings { Mode = "Graphing" });
            foreach (var k in new[] { "2", "varx", "+", "1" }) gvm.Press(k);
            Check("vm graph function", gvm.Active.IsFunction, true);
            Check("vm graph label", gvm.Active.ExpressionText, "y =");
            Check("vm graph shows function", gvm.Active.ResultText, "2x+1");
            Check("vm graph not in total", gvm.TotalValue, 0m);
            var fnTape = TapeBuilder.Build(gvm, gvm.Active);
            Check("vm graph tape", string.Join("|", fnTape.Select(l => l.Text)), "y = 2x+1");
            gvm.Press("=");
            Check("vm graph equals keeps function", gvm.Screens[0].Expression, $"2{X}+1");
            Check("vm graph equals moves on", gvm.Screens.Count, 2);
            Check("vm graph color", gvm.Screens[0].GraphColor.HasValue, true);
            CalcEngine.Angle = AngleMode.Deg; CalcEngine.Time = false; CalcEngine.TimeUnitSeconds = 60m;

            // ---- Updater: release parsing ----
            Check("ver v-prefix", Releases.ParseVersion("v1.2.3")?.ToString(), "1.2.3");
            Check("ver short", Releases.ParseVersion("1.2")?.ToString(), "1.2.0");
            Check("ver suffix", Releases.ParseVersion("v2.0.1-beta")?.ToString(), "2.0.1");
            Check("ver junk", Releases.ParseVersion("latest"), null);
            Check("newer", Releases.IsNewer(new Version(1, 1, 0), new Version(1, 0, 0, 0)), true);
            Check("not newer same", Releases.IsNewer(new Version(1, 0), new Version(1, 0, 0, 5)), false);
            Check("sha parse", Releases.ParseSha256("ABCDEF0123456789abcdef0123456789ABCDEF0123456789abcdef0123456789  x.exe"),
                  "abcdef0123456789abcdef0123456789abcdef0123456789abcdef0123456789");
            Check("sha none", Releases.ParseSha256("nothing here"), null);
            const string releaseJson = """
                {"tag_name":"v1.2.0","name":"Multi-Screen Calculator 1.2.0","body":"Notes","html_url":"https://example/r",
                 "draft":false,"prerelease":false,"assets":[
                   {"name":"MultiScreenCalc.exe","browser_download_url":"https://example/a","size":10},
                   {"name":"MultiScreenCalculator-Setup-1.2.0.exe","browser_download_url":"https://example/b","size":20},
                   {"name":"MultiScreenCalculator-Setup-1.2.0.exe.sha256","browser_download_url":"https://example/c","size":1}]}
                """;
            var rel = Releases.Parse(releaseJson)!;
            Check("release version", rel.Version.ToString(), "1.2.0");
            Check("release installer", rel.Installer?.Name, "MultiScreenCalculator-Setup-1.2.0.exe");
            Check("release checksum", rel.Checksum?.Name, "MultiScreenCalculator-Setup-1.2.0.exe.sha256");
            Check("notes plain text", Releases.NotesToPlainText("## Download\n\n| File | What |\n|---|---|\n| **a.exe** | Installer |\n\n- Uses [GitHub](https://x)\n"),
                  "Download\n\n• a.exe — Installer\n\n• Uses GitHub");
            Check("release prerelease skipped", Releases.Parse(releaseJson.Replace("\"prerelease\":false", "\"prerelease\":true")), null);
            Check("release program", rel.Program?.Name, "MultiScreenCalc.exe");
            Check("release no digest", rel.Installer?.Sha256, null);
            string digest = new string('c', 64);
            var withDigest = Releases.Parse(releaseJson.Replace("\"size\":20}", $"\"size\":20,\"digest\":\"sha256:{digest.ToUpperInvariant()}\"}}")
                                                       .Replace("\"size\":10}", "\"size\":10,\"digest\":\"md5:abc\"}"))!;
            Check("release digest", withDigest.Installer?.Sha256, digest);
            Check("release digest not sha256", withDigest.Program?.Sha256, null);
            Check("release version text", withDigest.VersionText, "1.2.0");

            // ---- Updater: what it remembers between starts ----
            var now = new DateTime(2026, 12, 13, 12, 0, 0);
            Version v14 = new(1, 4, 0), v15 = new(1, 5, 0);
            var us = new AppSettings();
            Check("record none", UpdateRecord.AfterStart(us, v14, false, _ => false, now, out _, out _), UpdateRecord.Outcome.None);
            UpdateRecord.Starting(us, v15);
            us.UpdateInstallerPid = 42;
            Check("record still installing", UpdateRecord.AfterStart(us, v14, false, pid => pid == 42, now, out _, out _), UpdateRecord.Outcome.StillInstalling);
            Check("record kept while installing", us.UpdateInstalling, "1.5.0");
            Check("record installed", UpdateRecord.AfterStart(us, v15, true, pid => pid == 42, now, out var wanted, out _), UpdateRecord.Outcome.Installed);
            Check("record installed version", wanted?.ToString(), "1.5.0");
            Check("record cleared", us.UpdateInstalling, null);
            UpdateRecord.Starting(us, v15);
            Check("record failed", UpdateRecord.AfterStart(us, v14, true, _ => false, now, out _, out bool told), UpdateRecord.Outcome.NotInstalled);
            Check("record failed not told before", told, false);
            Check("record failed version", us.UpdateFailed, "1.5.0");
            Check("record waits a day", UpdateRecord.RecentlyFailed(us, v15, now.AddHours(19)), true);
            Check("record tries again", UpdateRecord.RecentlyFailed(us, v15, now.AddHours(21)), false);
            Check("record newer not held", UpdateRecord.RecentlyFailed(us, new Version(1, 5, 1), now), false);
            Check("record clock set back", UpdateRecord.RecentlyFailed(us, v15, now.AddDays(-3)), false);
            UpdateRecord.Starting(us, v15);
            UpdateRecord.AfterStart(us, v14, true, _ => false, now.AddDays(1), out _, out told);
            Check("record failed again told before", told, true);
            UpdateRecord.AfterStart(us, v15, false, _ => false, now, out _, out _);
            Check("record failure forgotten once in", us.UpdateFailed, null);
            us.SkipVersion = "1.5.0";
            Check("record skipped", UpdateRecord.Skipped(us, v15), true);
            Check("record skip per version", UpdateRecord.Skipped(us, new Version(1, 5, 1)), false);

            // ---- Updater: one download at a time ----
            // (Away from the window's thread, so waiting for it here can't lock up.)
            string shared = Task.Run(async () =>
            {
                var said = new List<string>();
                var downloads = new SharedDownload();
                int started = 0;
                TaskCompletionSource<string> end = new();
                IProgress<double> report = null!;
                CancellationToken stop = default;
                Task<string> Get(string file, IProgress<double>? p = null, CancellationToken ct = default) => downloads.Get(file, (progress, token) =>
                {
                    started++;
                    report = progress;
                    stop = token;
                    var mine = end = new TaskCompletionSource<string>();
                    token.Register(() => mine.TrySetCanceled(token));
                    return mine.Task;
                }, p, ct);
                static async Task<string> Outcome(Task<string> t)
                {
                    try { return await t.WaitAsync(TimeSpan.FromSeconds(5)); }
                    catch (OperationCanceledException) { return "canceled"; }
                    catch (Exception ex) { return ex.Message; }
                }

                var seen = new Seen();
                Task<string> silent = Get("a");
                report.Report(0.4);
                Task<string> click = Get("a", seen);
                report.Report(0.7);
                end.SetResult("done");
                said.Add($"{await Outcome(silent)} {await Outcome(click)} {started} {string.Join("/", seen.Values.Select(v => v.ToString(CultureInfo.InvariantCulture)))}");

                using var cancel = new CancellationTokenSource();
                silent = Get("a");
                click = Get("a", seen, cancel.Token);
                cancel.Cancel();
                said.Add($"{await Outcome(click)} {stop.IsCancellationRequested}"); // the other one goes on
                end.SetResult("done");
                said.Add($"{await Outcome(silent)} {started}");

                using var cancelAlone = new CancellationTokenSource();
                click = Get("a", seen, cancelAlone.Token);
                cancelAlone.Cancel();
                said.Add($"{await Outcome(click)} {stop.IsCancellationRequested}"); // nobody left: it stops
                click = Get("a");
                said.Add(started.ToString()); // and the next one starts afresh
                silent = Get("a");
                end.SetException(new IOException("failed"));
                said.Add($"{await Outcome(click)} {await Outcome(silent)}");
                click = Get("a");
                Task<string> other = Get("b");
                said.Add(started.ToString()); // another file is a download of its own
                end.SetResult("b done");
                said.Add(await Outcome(other));
                return string.Join("; ", said);
            }).GetAwaiter().GetResult();
            Check("downloads shared", shared, "done done 1 0.4/0.7; canceled False; done 2; canceled True; 4; failed failed; 6; b done");

            // ---- Active screen highlight ----
            static string Bg(ScreenViewModel s) => ((System.Windows.Media.SolidColorBrush)s.BackgroundBrush).Color.ToString();
            static string Bd(ScreenViewModel s) => ((System.Windows.Media.SolidColorBrush)s.BorderBrush).Color.ToString();
            var hvm = new MainViewModel(new AppSettings());
            hvm.AddScreen();
            var act = hvm.Active; var other = hvm.Screens[0];
            Check("highlight default fill", Bg(act), "#FF2A4BA5");
            Check("highlight default border", Bd(act), "#FF9CB8FF");
            hvm.SetHighlightFill("#1f8a4c");
            Check("highlight custom fill", Bg(act), "#FF1F8A4C");
            hvm.SetHighlightFill("None");
            Check("highlight no fill", Bg(act), Bg(other));
            hvm.SetHighlightBorder("#ff6b6b");
            Check("highlight custom border", Bd(act), "#FFFF6B6B");
            Check("highlight inactive no border", Bd(other), "#00FFFFFF");
            hvm.SetHighlightBorder("None");
            Check("highlight no border", Bd(act), "#00FFFFFF");
            hvm.SetHighlightFill(null);
            hvm.SetHighlightBorder(null);
            Check("highlight reset", $"{Bg(act)} {Bd(act)}", "#FF2A4BA5 #FF9CB8FF");

            // ---- Log: personal details are masked ----
            var names = LogPrivacy.NamesFor(("anna", LogPrivacy.UserMark), ("ANNAS-PC", LogPrivacy.PcMark), ("Anna Smith", LogPrivacy.NameMark),
                                            ("Smith", LogPrivacy.NameMark), ("calc", LogPrivacy.UserMark), ("al", LogPrivacy.UserMark));
            void Masks(string name, string text, string expected)
            {
                string once = LogPrivacy.Scrub(text, names);
                Check("mask " + name, once, expected);
                Check("mask twice " + name, LogPrivacy.Scrub(once, names), expected);
            }
            Masks("path in quotes", @"Access to the path 'C:\Users\anna\Desktop\Taxes 2026.mscalc' is denied.", @"Access to the path 'C:\…\*.mscalc' is denied.");
            Masks("path with apostrophe", @"Could not find file 'D:\Bob's sums\rent.csv'.", @"Could not find file 'D:\…\*.csv'.");
            Masks("path with ellipsis", @"Could not find file 'D:\Bob…\rent….csv'.", @"Could not find file 'D:\…\*.csv'.");
            Masks("path in a stack trace", @"   at MultiScreenCalc.App.Main() in C:\Users\bob\src\App.xaml.cs:line 12", @"   at MultiScreenCalc.App.Main() in C:\…\*.cs:line 12");
            Masks("path without a file type", @"Could not find a part of the path 'C:\Users\bob\Sessions'.", @"Could not find a part of the path 'C:\…'.");
            Masks("words after a path", @"Access to the path 'C:\Users\bob\Sessions' is denied.", @"Access to the path 'C:\…' is denied.");
            Masks("path of a share", @"The network path '\\homeserver\bob\sums.mscalc' was not found", @"The network path '\\<share>\…\*.mscalc' was not found");
            Masks("path of a share, no quotes", @"Saved to \\homeserver\bob\sums.mscalc", @"Saved to \\<share>\…\*.mscalc");
            Masks("long path", @"in \\?\C:\Users\bob\a.json", @"in C:\…\*.json");
            Masks("file address", "in file:///C:/Users/bob/a.json", @"in C:\…\*.json");
            Masks("file name", "The file 'Bob….mscalc' is in use", "The file '*.mscalc' is in use");
            Masks("session name", "A session named “Bob's rent” already exists.", "A session named “…” already exists.");
            Masks("what was typed", "The input string '1234.56+7' was not in a correct format.", "The input string '…' was not in a correct format.");
            Masks("names", "Anna Smith (ANNAS-PC\\Anna), Smith; Annabel stays", "<name> (<pc>\\<user>), <name>; Annabel stays");
            Masks("common and short names stay", "Multi-Screen Calc, al", "Multi-Screen Calc, al");
            Masks("email", "Mail anna.smith+x@example.co.uk now", "Mail <email> now");
            Masks("addresses", "From 192.168.1.20 and ip=8.8.8.8 and fe80::1c2d:3e4f%12, not 127.0.0.1", "From <ip> and ip=<ip> and <ip>, not 127.0.0.1");
            Masks("versions stay", "Version=1.5.0.0, version 10.0.0.1, v1.2.3.4, 1.5.0 at 12:30:45", "Version=1.5.0.0, version 10.0.0.1, v1.2.3.4, 1.5.0 at 12:30:45");
            Masks("account", "S-1-5-21-1004336348-1177238915-682003330-1001 asked", "<account> asked");
            Masks("location", "at 47.60621, -122.33207", "at <location>");
            Masks("proxy", "The proxy tunnel request to proxy 'http://bob:pw@proxy.corp.example:8080/' failed (proxy.corp.example:8080)",
                  "The proxy tunnel request to proxy '<address>' failed (<address>)");
            Masks("look-alike host", "https://github.com.corp.example/x", "<address>");
            Masks("GitHub stays", "No such host is known. (api.github.com:443) https://api.github.com/repos", "No such host is known. (api.github.com:443) https://api.github.com/repos");
            Masks("type names stay", "The type initializer for 'MultiScreenCalc.Services.Storage' threw an exception.", "The type initializer for 'MultiScreenCalc.Services.Storage' threw an exception.");
            Check("mask lines", LogPrivacy.Scrub("one\r\nin C:\\Users\\bob\\a.txt\r\nanna", names), "one\r\nin C:\\…\\*.txt\r\n<user>");
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            Check("mask this user's folder", LogPrivacy.Scrub($"in {home}\\x.txt").Contains(home, StringComparison.OrdinalIgnoreCase), false);
            if (Environment.MachineName.Length >= 3)
                Check("mask this PC's name", LogPrivacy.Scrub($"on {Environment.MachineName}."), $"on {LogPrivacy.PcMark}.");

            // ---- Log: the file ----
            string logDir = Path.Combine(Path.GetTempPath(), "MultiScreenCalc-selftest-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(logDir);
            try
            {
                File.WriteAllText(Path.Combine(logDir, "error.log"), "[2026-12-01] old problem in 'C:\\Users\\anna\\Taxes.mscalc'\r\n");
                var file = new LogFile(logDir, maxBytes: 8 * 1024, mask: t => LogPrivacy.Scrub(t, names));
                file.TakeOver("error.log");
                file.TakeOver("updates.log");
                Check("log flushed", file.Flush(5000), true);
                Check("log takes over an old log", file.ReadAll().Contains(@"old problem in 'C:\…\*.mscalc'"), true);
                Check("log removes the old log", File.Exists(Path.Combine(logDir, "error.log")), false);
                for (int i = 0; i < 3; i++) file.Write("WARN", "Anna's screens couldn't be saved");
                file.Write("INFO", "next");
                string written = file.ReadAll();
                Check("log line masked", written.Contains("[WARN] <user>'s screens couldn't be saved"), true);
                Check("log has no name", written.Contains("anna", StringComparison.OrdinalIgnoreCase), false);
                Check("log repeats counted", written.Split("couldn't be saved").Length - 1 + (written.Contains("(the line above came 2 more times)") ? 10 : 0), 11);
                for (int i = 0; i < 500; i++) file.Write("INFO", $"line {i} {new string('x', 80)}");
                written = file.ReadAll();
                Check("log keeps the newest", written.Contains("line 499 "), true);
                Check("log drops the oldest", written.Contains("line 0 "), false);
                Check("log in order", written.IndexOf("line 498 ", StringComparison.Ordinal) < written.IndexOf("line 499 ", StringComparison.Ordinal), true);
                Check("log size limit", new FileInfo(file.FilePath).Length <= 8 * 1024 && new FileInfo(file.OldPath).Length <= 8 * 1024, true);
                Check("log files", string.Join(",", Directory.GetFiles(logDir).Select(Path.GetFileName).OrderBy(f => f)), "app.log,app.log.old");
                file.Write("ERROR", new string('y', 100_000));
                Check("log cuts long messages", file.ReadAll().Length < 40_000, true);
                using (File.Open(file.FilePath, FileMode.Open, FileAccess.Read, FileShare.None))
                {
                    file.Write("INFO", "while another program has it");
                    Check("log survives a locked file", file.Flush(5000), true);
                }
                file.Write("INFO", "after that");
                Check("log goes on after a locked file", file.ReadAll().Contains("after that"), true);
            }
            finally
            {
                Directory.Delete(logDir, true);
            }
            Check("log tail starts at a line", LogFile.Tail("C:\\Users\\bob\\a\nsecond\nthird", 20), "second\nthird");
            Check("log tail short text", LogFile.Tail("all of it", 100), "all of it");
            string report = LogReport.Build(new[] { "About line" }, "Log line", new[] { ("Update installer: x.log", @"Dest filename: C:\Users\bob\AppData\x.exe") });
            Check("report has its parts", report.Contains("About line") && report.Contains("Log line") && report.Contains("== Update installer: x.log =="), true);
            Check("report masks installer logs", report.Contains(@"Dest filename: C:\…\*.exe"), true);
            Check("report empty log", LogReport.Build(Array.Empty<string>(), "", Array.Empty<(string, string)>()).Contains("(empty)"), true);
        }
        catch (Exception ex)
        {
            fail++;
            log.AppendLine("EXCEPTION " + ex);
        }

        log.Insert(0, $"{pass} passed, {fail} failed{Environment.NewLine}");
        File.WriteAllText(outPath, log.ToString());
        return fail;
    }

    /// <summary>Notes the progress it's told, right away (Progress&lt;T&gt; does so later, on another thread).</summary>
    private sealed class Seen : IProgress<double>
    {
        public List<double> Values { get; } = new();
        public void Report(double value) => Values.Add(value);
    }
}
