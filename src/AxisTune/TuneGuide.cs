using System;
using System.Globalization;
using AxisTune.Core;

namespace AxisTune
{
    // Numeric fields have one shared source for their label, default and accessible explanation.
    // Radio groups use the group key plus the option index, independent of the translated caption.
    internal enum TuneTopic
    {
        Calculation, Axis, Curve, Definition, TableKind, Table, Cap,
        Rate, ClassicPower, Threshold, CapX, CapY, Scale, Power, OutputOffset, Decay, Limit,
        JumpSpeed, JumpRatio, SyncSpeed, Gamma, Motivity, Smooth,
        Multiplier, Yx, Lr, Ud, Snap, MaxSpeed,
        DomainX, DomainY, RangeX, RangeY, Norm, InputMs, ScaleMs, OutputMs,
        Bypass, Dpi, Hz, Interval, MinMs, MaxMs,
        Tabs, Metric, Flip, Extent, Readout, Reset, Library, Save, Apply, Connection, Back
    }

    internal sealed class TuneTip
    {
        public readonly string Title, Body, Example, Up, Down, Default, Context;
        public bool Numeric => Up.Length != 0;
        public TuneTip(string title, string body, string example, string up = "", string down = "", string standard = "", string context = "CS2")
        {
            Title = title;
            Body = body;
            Example = example;
            Up = up;
            Down = down;
            Default = standard;
            Context = context;
        }
        public string Spoken => Title + "。" + (Default.Length > 0 ? "默认 " + Default + "。" : "") + Body +
            (Numeric ? " 调大时，" + Up + " 调小时，" + Down : "") + " " + Context + "，" + Example;
    }

    internal static class TuneGuide
    {
        static string F(double value) => value.ToString("0.####", CultureInfo.InvariantCulture);
        static TuneTip Value(string name, string standard, string purpose, string up, string down, string example)
            => new TuneTip(name, purpose, example, up, down, standard);
        static TuneTip Info(string name, string purpose, string example) => new TuneTip(name, purpose, example);
        static TuneTip Action(string name, string purpose, string example) => new TuneTip(name, purpose, example, context: "提示");

        internal static TuneTip Describe(TuneTopic key, Tuning t, bool editingY = false, int option = -1)
        {
            var c = t.Separate && editingY ? t.Y : t.X;
            bool gain = c.Gain;
            bool both = c.Cap == LimitKind.Both;
            string unit = t.Dpi > 0 ? " in/s" : " c/ms";
            string units = t.Dpi > 0 ? "这里按英寸/秒计算。" : "这里按每毫秒的位移计数计算。";
            string target = gain ? "增益" : "倍率";
            bool slowing = (c.Kind == CurveKind.Linear || c.Kind == CurveKind.Classic) &&
                c.Cap != LimitKind.Input && c.CapY > 0 && c.CapY < 1;
            switch (key)
            {
                case TuneTopic.Calculation:
                    return option switch
                    {
                        0 => Info("整体", "把左右和上下的移动合成一个速度，再用同一条曲线调整。", "斜着拉到头线时，两个方向一起加速。初次使用选这个。"),
                        1 => Info("分开 X / Y", "水平和垂直单独算速度，各用一条曲线。斜向移动可能改变方向。", "想让左右转身加速、上下瞄准保持原速，可以只给 X 轴开加速。"),
                        _ => Info("计算方式", "整体共用一条曲线。分开后，左右和上下可以有不同的加速方式。", "先用整体。只想让上下慢一点，直接改「灵敏度」里的纵横比。")
                    };
                case TuneTopic.Axis:
                    return option switch
                    {
                        0 => Info("水平 X", "下方参数只影响左右移动。切到 Y 轴会保留这里的设置。", "想试快速转身时多走一点，先在这里选「自然」。"),
                        1 => Info("垂直 Y", "下方参数只影响上下移动。切回 X 轴会保留这里的设置。", "想让上下找头线的速度保持一致，可以把 Y 轴加速设为关闭。"),
                        _ => Info("编辑轴", "选择下面要改的方向。X 管左右，Y 管上下。", "先选水平 X 调转身，再看垂直 Y 是否也需要调整。")
                    };
                case TuneTopic.Curve:
                    return option < 0 ? Info("加速曲线", "决定同样的移动距离，快划和慢划时分别会转多少。", "只做角度校准，可以关闭加速。") : CurveTip((CurveKind)option);
                case TuneTopic.Definition:
                    return option switch
                    {
                        0 => Info("按灵敏度定义", "曲线描述不同手速下的移动倍率。1 倍保持原样，1.2 倍表示同样的移动多走 20%。", "想让慢速瞄准不变、快甩时多转一点，先用这个定义。"),
                        1 => Info("按增益定义", "曲线描述手再快一点时，输出速度增加多少。增益 1.2 不代表整段移动都放大 20%。", "想让微调到转身的过渡更平缓，可以切到增益，再看右侧的灵敏度曲线。"),
                        _ => Info("曲线定义", "左侧选项会改变计算方式。灵敏度看移动倍率，增益看速度变化有多快。", "比较两种定义时，把右侧图表固定在「灵敏度」，更容易看出手感差异。")
                    };
                case TuneTopic.TableKind:
                    return option switch
                    {
                        0 => Info("第二列填灵敏度", "每行先填输入速度，再填倍率。1 保持原速，1.2 放大 20%。", "输入 10,1.2 表示在速度 10 时，横移比原来多 20%。"),
                        1 => Info("第二列填输出速度", "每行填一对速度。切换定义不会自动换算原来的数字。", "速度 10 时想多转 20%，这里应填 10,12。"),
                        _ => Info("纵轴含义", "选择第二列按倍率还是按输出速度读取。切换前先核对数值。", "想让速度 10 对应 1.2 倍，按倍率填 10,1.2，按速度填 10,12。")
                    };
                case TuneTopic.Table:
                    return new TuneTip("查找表数据", "每行填「输入速度，" + (gain ? "输出速度" : "倍率") + "」。填 2 至 257 组正数，第一列从小到大排列。",
                        gain ? "保留慢速点 2,2，再加 10,12，试试快甩时多转 20%。" : "保留慢速点 2,1，再加 10,1.2，试试快甩时多转 20%。",
                        "第一列增大，要划得更快。第二列增大，移动更远。", "第一列减小，更早到达。第二列减小，移动更短。");
                case TuneTopic.Cap:
                    return option switch
                    {
                        0 => Info("按输出限制", "指定" + target + "的上限。什么时候达到上限，由曲线决定。", "不希望快甩时转得过多，先用这个选项限制高速端。"),
                        1 => Info("按输入限制", "指定从哪种手速开始封顶。封顶时的" + target + "由曲线决定。", "想让两次不同速度的快速转身更接近，可以试试提前封顶。"),
                        2 => Info("同时限制输入和输出", "指定在哪个手速达到哪个" + target + "。程序根据这两个值计算曲线强度。", "希望在固定手速结束加速，且不再继续增大，就一起设定两个上限。"),
                        _ => Info("限制方式", "输入限制看手速，输出限制看" + target + "。双限把两者一起定下来。", "快甩时容易转过头，先从输出上限入手。")
                    };
                case TuneTopic.Rate:
                    if (slowing)
                        return Value("加速度", "0.005", "输出上限低于 1，这条曲线会减速。这里控制减速有多快。",
                        "提速后倍率下降得更快。", "减速更缓，手要划得更快才会明显变慢。", "甩枪时转不够远，先检查输出上限是否低于 1。");
                    return Value("加速度", "0.005", "超过起始速度后，这个值决定曲线升得有多快。",
                        "同样的手速下加速更明显，较早到达上限。", "倍率变化更缓，快慢移动的差别缩小。", "慢瞄很准，但大幅转身不够远，可以小幅调大。");
                case TuneTopic.ClassicPower:
                    return Value("经典指数", "2.5", "决定加速集中在哪段手速。设为 2 时等同于线性。",
                        "曲线更弯，变化更集中在高速段。", "曲线更平，低速段也更容易感觉到变化。", "想保留小幅跟枪的手感，把更多变化留给大甩枪，可试 2.5。");
                case TuneTopic.Threshold:
                    return Value("起始速度", "0" + unit, "手速超过这个值才开始改变倍率。" + units,
                        "要划得更快才触发，慢移区更宽。", "轻轻一动也更容易触发，设为 0 就从起步开始。", "微调准星时感觉忽快忽慢，可以调大一点，让小动作保留原速。");
                case TuneTopic.CapX:
                    return Value("输入上限", "15" + unit, "手速达到这里，曲线的" + target + "就固定下来。" + (both ? "双限时必须大于 0。" : "设为 0 取消这个限制。"),
                        both ? "同一个目标要划得更快才能达到。" : "加速区间更长，可以达到更高的上限。",
                        both ? "同一个目标会在较慢的手速达到。" : "更早封顶，高速段变化更小。", "两次大幅甩枪的转身角度差很多，可以试试让加速早些封顶。");
                case TuneTopic.CapY:
                    return Value("输出上限", "1.5×", "限制这条曲线的" + target + "。" + (both ? "双限时需要正数。" : "设为 0 表示不设上限。"),
                        "允许高速移动有更大的响应。", "高速段响应减弱。线性或经典低于 1 时会减速。", gain ? "想控制快甩时的速度增长，可略微调低，再看右侧的实际倍率。" : "想保留转身速度又怕甩过头，可把上限从 1.5 试着降到 1.3。");

                case TuneTopic.Scale:
                    return Value("缩放", "1", "影响幂函数怎样读取手速。可以理解为先把手速乘上这个数。",
                        "同样的动作会按更快的速度计算。", "同样的动作会按更慢的速度计算。", "转身要划很远才跟得上，轻微调大并对照曲线的中段。");
                case TuneTopic.Power:
                    return Value("幂指数", "0.05", "决定幂函数在低速和高速之间变化多快。",
                        "快慢手速的倍率差通常更明显。", "倍率变化减弱，更接近固定灵敏度。", "想让慢速跟枪和快速转身差别小一些，可以调小。");
                case TuneTopic.OutputOffset:
                    if (both && !gain)
                        return Value("起始倍率", "0×", "幂函数同时选用「灵敏度」和「双限」时，驱动忽略起始倍率。",
                        "当前组合下，调高不会加快慢移。", "当前组合下，调低不会减慢微调。", "想改变慢速瞄准的手感，先把限制方式切换到「输出」。");
                    return Value("起始倍率", "0×", "给低速移动设一个起步倍率。0 表示不设固定起步倍率。",
                        "通常会让轻微移动走得更远。", "通常会让起步更细，太低可能感觉拖手。", "轻轻修正爆头线时准星几乎不动，可以先提高一点起始倍率。");
                case TuneTopic.Decay:
                    return Value("衰减率", "0.1", "决定自然曲线过了起始速度后，多快接近目标倍率。",
                        "较短的手速区间内就能接近目标。", "过渡更长、更缓，需要划得更快。", "从跟枪切到转身时感觉突然加速，试着调小，观察蓝线是否变缓。");
                case TuneTopic.Limit:
                    return Value("渐近倍率", "1.5×", "速度越快，倍率越接近这个目标。1 保持原速，低于 1 会减速。",
                        "同样距离的快甩能转得更远。", "快甩时转得更少，低于 1 会减速。", "日常瞄准合适、快速转身稍嫌慢，可以从 1.2 倍开始预览。");
                case TuneTopic.JumpSpeed:
                    return Value("跳变速度", "15" + unit, "从低速档切向高速档的手速分界。" + units,
                        "需要更快的动作才会切档。", "更容易进入第二档，微调时也可能触发。", "小范围跟枪时总跳到另一档，试着调高这个分界。");
                case TuneTopic.JumpRatio:
                    return Value("跳变倍率", "1.5×", "切到第二档时要接近的" + target + "。高于 1 加快，低于 1 减慢。",
                        "第二档的响应更强，快划能走得更远。", "第二档的响应降低，回到 1 则两档一致。", "近距离急转总甩过目标，可以调低第二档并复测。");
                case TuneTopic.SyncSpeed:
                    return Value("同步速度", "5" + unit, "同步曲线从低速向高速过渡的中心位置。" + units,
                        "过渡向右移，常用手速下转得更慢。", "过渡向左移，更早进入高速段。", "跟枪时准星已经跑得太快，把中心移到更高的手速试试。");
                case TuneTopic.Gamma:
                    return Value("伽马", "1", "控制同步曲线中间一段的坡度，两端的目标由动力系数决定。",
                        "过渡更陡，小幅提速就会有明显变化。", "过渡更缓，快慢档之间更容易控制。", "从微调切到拉枪时有突兀的速度变化，可以调小。");
                case TuneTopic.Motivity:
                    return Value("动力系数", "1.5", "决定慢速和快速两端能拉开多大差距。必须大于 1。",
                        "慢移更细，快甩更快，两端差距更大。", "越接近 1，快慢移动的手感越接近。", "想保留远距离小幅修正，同时让转身更快，可以稍微调大。");
                case TuneTopic.Smooth:
                    return c.Kind == CurveKind.Jump
                        ? Value("平滑度", "0.5", "控制切档过程的宽度。范围为 0 到 1，不会对移动做时间平均。",
                            "两档逐渐衔接，变化更柔和。", "切换更突然，0 时直接换档。", "甩枪一过分界就猛地跳一下，可以增大平滑度。")
                        : Value("平滑度", "0.5", "控制同步曲线两端的转折是否圆润。范围为 0 到 1。",
                            "两端的转折更圆缓。", "两端转折更鲜明，接近折线。", "从小幅跟枪开始提速时觉得有明显拐点，试试调大。");
                case TuneTopic.Multiplier:
                    return Value("灵敏度倍率", "1×", t.Dpi >= 50 && t.Dpi <= 100000 && t.Multiplier >= .01 && t.Multiplier <= 100 ? "整体调整移动距离。已开启 DPI 换算，当前基础倍率约 " + F(t.Multiplier * 1000 / t.Dpi) + "×。" : "按同一比例改变所有方向的移动距离。1 倍保留原来的基础速度。",
                        "同样的手部动作能转得更远。", "需要移动更长距离，微调时更细。", "若所有方向都偏快，试试从 1 调到 0.95，整体少走 5%。");
                case TuneTopic.Yx:
                    return Value("纵横比   Y / X", "1×", "单独调整上下移动的距离，左右不变。",
                        "抬枪、向下拉枪都会更快。", "相同的手部移动，上下走得更少。", "上下微调容易过头？试试 0.9，纵向少走 10%。");
                case TuneTopic.Lr:
                    return Value("向左倍率   L / R", "1×", "单独调整向左移动的距离，向右和上下不变。",
                        "往左拉枪能转得更远。", "往左拉枪会更慢、更短。", "只有向左甩枪总过头，可以试 0.98。测角度前恢复为 1。");
                case TuneTopic.Ud:
                    return Value("向上倍率   U / D", "1×", "单独调整向上移动的距离，向下和左右不变。",
                        "往上抬准星时走得更远。", "向上微调更细，向下不受影响。", "向上找头线总抬高一点，可试 0.98。测角度前恢复为 1。");
                case TuneTopic.Snap:
                    return Value("角度吸附", "0°", "把接近水平或垂直的移动拉直。首页的角度校准则是整体旋转方向。",
                        "更大的偏斜也会被拉直，斜向微调更难。", "保留更多自然偏移，设为 0° 关闭。", "横拉会更直，斜向跟枪更难。测角时请设为 0°。");
                case TuneTopic.MaxSpeed:
                    return Value("输入速度上限", "0" + unit, "超过限制的手速会先被压到上限，再计算曲线。0 表示不限速。",
                        "允许更快的动作通过，限制更少。", "更早限制速度，快速移动可能跟不上手。", "快速转身时像碰到速度上限，先检查这里，通常保持 0 即可。");
                case TuneTopic.DomainX:
                case TuneTopic.DomainY:
                    bool x = key == TuneTopic.DomainX;
                    return Value(x ? "X 输入权重" : "Y 输入权重", "1×", "计算加速时，把" + (x ? "左右" : "上下") + "动作当作多快的移动。关闭加速时通常看不出变化。",
                        "相同手速会更早走到曲线的高速段。", "需要划得更快才达到相同的加速程度。", x ? "想让左右快速转身早些触发加速，可以略微调大。" : "向上找头线时太容易触发加速，可以略微调小。");
                case TuneTopic.RangeX:
                case TuneTopic.RangeY:
                    bool horizontal = key == TuneTopic.RangeX;
                    return Value(horizontal ? "X 输出权重" : "Y 输出权重", "1×", "放大或缩小" + (horizontal ? "左右" : "上下") + "方向由曲线带来的额外变化，保留基础倍率。",
                        "加速或减速的效果更强。", "效果更接近原速，0 表示去掉这部分变化。", horizontal ? "只想加强横向甩枪，慢速瞄准保持原样，可以调大试试。" : "只想减弱上下移动的加速效果，可以调小。");
                case TuneTopic.Norm:
                    return Value("距离范数   Lp", "2", "决定斜着移动时，怎样把水平和垂直速度合成一个手速。2 按直线距离计算。",
                        "更看重较快的轴，合成速度通常更低。", "两个方向更多地相加，合成速度通常更高。", "只影响斜向的速度计算。斜拉枪时过早加速，可从 2 略调大。");
                case TuneTopic.InputMs:
                    return Value("输入平滑", "0 ms", "先把最近几次手速平均，再决定加速多少。0 表示关闭。",
                        "短暂的手速波动影响更小，提速反应更慢。", "更快跟随当前手速，波动也更明显。", "匀速跟枪时加速忽快忽慢，可在开启加速后小幅尝试。");
                case TuneTopic.ScaleMs:
                    return Value("倍率平滑", "0 ms", "让曲线算出的倍率逐渐过渡。0 表示立即使用新倍率。",
                        "倍率切换更缓，减速后也会多保留一会儿。", "更快切回当前手速对应的倍率。", "快甩结束后微调仍然过快，可以把这项调低。");
                case TuneTopic.OutputMs:
                    return Value("输出平滑", "0 ms", "直接平滑最终移动，可能使急停和变向变慢。和轨迹图刷新无关。",
                        "细小变化更少，响应也可能更迟缓。", "动作更直接，0 表示关闭。", "急停后准星像还在滑，或反向跟枪偏慢，可以先试 0。");

                case TuneTopic.Bypass:
                    return option switch
                    {
                        0 => Info("启用处理", "对选定鼠标使用已配置的角度、倍率和曲线。要生效仍需确认应用。", "只想校准横移，可以保留「启用」，再将加速曲线设为关闭。"),
                        1 => Info("暂停处理", "让这只鼠标跳过全部 Raw Accel 修正。鼠标仍能移动，原参数保留。", "暂停后角度校正也会停用。想保留校准角度，只需关闭曲线。"),
                        _ => Info("Raw Accel 处理", "启用会使用这只鼠标的配置，暂停会暂时跳过所有修正。", "要比较有无角度校正的区别，先确认选对了鼠标。")
                    };
                case TuneTopic.Dpi:
                    return Value("设备 DPI", "0", "填鼠标真实 DPI，按 1000 ÷ DPI 换算输入。0 表示不换算，不会修改鼠标硬件。",
                        "填入更大的非零值，换算后的基础倍率更小。", "填入更小的非零值，换算后的基础倍率更大。", "保持默认倍率且关闭加速时，填 800 会变成 1.25 倍。只校准角度可留 0。");
                case TuneTopic.Hz:
                    return Value("回报率", "0 Hz", t.FixedInterval ? "固定间隔时，必须填写鼠标真实的回报率。不会改变鼠标硬件。" : "告诉程序鼠标每秒上报多少次移动。0 为自动，填写数值不会改变鼠标硬件。",
                        "对应间隔更短，相同位移可能被算得更快。", "对应间隔更长，相同位移可能被算得更慢。", "1000 Hz 对应 1 毫秒。填鼠标实际值，不确定时选动态并留 0。");
                case TuneTopic.Interval:
                    return option switch
                    {
                        0 => Info("动态间隔", "按实际收到移动的间隔估算速度，用上下限过滤异常间隔。", "回报率会波动时，从动态模式开始，先不改间隔上下限。"),
                        1 => Info("固定间隔", "按填写的回报率计算每次间隔。需填写真实的非零回报率。", "鼠标稳定在 1000 Hz 时会按 1 毫秒计算。填错可能改变加速时机。"),
                        _ => Info("采样间隔", "用每次上报的距离除以用时，估算手速。动态测时间，固定按回报率换算。", "手速估计会影响加速。没有明确需求时保留动态。")
                    };
                case TuneTopic.MinMs:
                    return Value("最短间隔", "0.0625 ms", t.Hz > 0 ? "回报率已填，当前最短间隔为 " + F(1000d / t.Hz) + " ms。回报率设为 0 后，以下调整才生效。" : "两次上报隔得太近时，按这里的最短用时计算。需要大于 0。",
                        "很短的间隔会被拉长，算出的峰值速度较低。", "允许更短的间隔，速度尖峰更明显。", "快甩时偶尔突然加速，先核对回报率。多数情况下保留默认值。");
                case TuneTopic.MaxMs:
                    return Value("最长间隔", "100 ms", "两次上报隔得太久时，按这里的最长用时计算。",
                        "允许按更长的停顿计算，重新移动时的估算速度可能更低。", "较早截断长停顿，重新移动时的估算速度可能更高。", "架点停住后再拉枪，第一下手感可能受影响。通常保留默认值。");
                case TuneTopic.Tabs:
                    return option switch
                    {
                        0 => Info("加速曲线", "设置慢划和快划时，鼠标移动相同距离分别转多少。", "只校准横移可以关闭加速。想快甩时转得更远，可试「自然」。"),
                        1 => Info("灵敏度", "调整整体速度、各方向倍率、吸附和速度上限。", "上下太快而左右合适，可以先试纵横比 0.9。"),
                        2 => Info("方向与平滑", "细调不同方向怎样触发加速，以及速度变化时响应有多快。", "先保留权重 1 和平滑 0。急停拖手时优先查看输出平滑。"),
                        _ => Info("设备", "设置这只鼠标的驱动处理、DPI 换算、回报率和采样间隔。", "只想调整角度时，不必填写 DPI 和回报率。")
                    };
                case TuneTopic.Metric:
                    return option switch
                    {
                        0 => Info("查看灵敏度", "横轴是手速，纵轴是同样的位移会被放大或缩小多少。这里只切换图表。", "曲线在 1 倍时保持原样，在 1.2 倍时同样的距离多转 20%。"),
                        1 => Info("查看输出速度", "横轴是输入速度，纵轴是经过调校后的速度。虚线代表原始输入。", "同样的手速下，线越高，转身越快。移动鼠标到图上可读数。"),
                        _ => Info("查看增益", "看手加快一点时，输出速度会增加多少。数值来自曲线附近的变化。", "若某段突然凸起，手稍一提速准星就可能蹿得更快。")
                    };
                case TuneTopic.Flip:
                    return Action("查看另一组方向", "在右移和下移、左移和上移之间切换预览。", "只切换视角。设置了左右或上下倍率时，可用它检查差异。");
                case TuneTopic.Extent:
                    return Action("横轴范围", "依次切换 20、50、100、200，单位为每毫秒的位移计数。", "小范围便于检查慢速微调，大范围便于看快甩。只改变图表。");
                case TuneTopic.Readout:
                    return Info("响应预览", "把鼠标移到曲线上读取数值。图表只比较稳定手速，不计算旋转和时间平滑。", "左边看慢速瞄准，右边看快速转身。两条线重合时只显示一条。");
                case TuneTopic.Reset:
                    return Action("重置参数", "恢复本页预览的默认值。已保存的方案、已生效的设置和校准角度不变。", "想保留当前草稿，先点「保存方案」。");
                case TuneTopic.Library:
                    return Action("我的调校方案", "载入之前保存的调校参数，先预览，再决定是否应用。", "方案含设备参数，换鼠标时请重新核对 DPI 和回报率。");
                case TuneTopic.Save:
                    return Action("保存调校方案", "把本页参数保存在本机，不会自动应用。", "角度单独保存在首页的「我的方案」。");
                case TuneTopic.Apply:
                    return Action("应用调校", "确认后修改所选鼠标的曲线、方向和设备参数，保留已生效的旋转角度。", "更改也会影响桌面。需要回退时，返回首页点「撤销应用」。");
                case TuneTopic.Back:
                    return Action("返回角度校准", "回到首页。当前鼠标和驱动状态不变时，重新打开本页可继续编辑。", "想在退出后保留本次修改，请先保存方案。");
                default:
                    throw new ArgumentOutOfRangeException(nameof(key));
            }
        }

        static TuneTip CurveTip(CurveKind kind) => kind switch
        {
            CurveKind.Off => Info("关闭加速", "手划得快或慢，基础倍率保持不变。已设置的校准角度仍然有效。", "只想修正横向拉枪时的上下偏差，先选这个。"),
            CurveKind.Linear => Info("线性", "超过起始速度后，手越快，倍率逐步升高。加速度越大，升得越快。", "想让快甩比慢瞄多走一点，先用小加速度试试。"),
            CurveKind.Classic => Info("经典", "用指数改变曲线弯曲程度。指数 2 对应线性，更大的指数把变化集中到高速端。", "想把大转身和小幅跟枪分得更开，可对比指数 2 和 2.5。"),
            CurveKind.Natural => Info("自然", "手速超过起始值后，倍率逐渐靠近设定目标，越接近目标变化越小。", "可试灵敏度定义、起始速度 5、衰减率 0.1、渐近倍率 1.2。"),
            CurveKind.Synchronous => Info("同步", "围绕一个中心手速，让慢移更细、快甩更快，两个方向的变化相互对应。", "远处瞄头和近处转身都想兼顾，可先调同步速度找到过渡位置。"),
            CurveKind.Power => Info("幂函数", "从较低的速度起步，用幂指数决定提速后倍率增长的幅度。", "慢速修正太迟钝时，先检查起始倍率和曲线低速端。"),
            CurveKind.Jump => Info("跳变", "用一个手速分界切换两档响应。平滑度越高，换档越渐进。", "慢速架点用一档，快速转身用另一档。换档太突然就调大平滑度。"),
            CurveKind.Table => Info("查找表", "自己指定几组手速及对应的倍率或输出速度，用这些点画出曲线。", "选灵敏度，分行填 2,1 和 10,1.2，就能比较两个手速下的转身幅度。"),
            _ => throw new ArgumentOutOfRangeException(nameof(kind))
        };
    }
}
