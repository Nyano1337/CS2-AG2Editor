namespace AG2.Core;

/// <summary>
/// User-facing purpose summaries inferred from catalog types, pins and fields.
/// Kept separate from generated schema/defaults and from serialized graph data.
/// </summary>
public static class NodeDescriptions
{
    public static string Purpose(CatalogEntry entry)
    {
        var name = entry.ClassName;
        if (name.StartsWith("CNmGraphDoc", StringComparison.OrdinalIgnoreCase)) name = name[11..];
        if (name.EndsWith("Node", StringComparison.Ordinal)) name = name[..^4];

        // These families differ only in the type of value they expose.
        foreach (var (type, label) in new[] { ("Bool", "布尔值"), ("Float", "浮点数"), ("ID", "标识符"),
            ("Vector", "向量"), ("Target", "目标"), ("BoneMask", "骨骼遮罩") })
        {
            if (name == type + "ControlParameter") return $"定义由外部逻辑设置的{label}参数，供动画图读取。";
            if (name == type + "ParameterReference") return $"读取已定义的{label}参数，供当前图中的其他节点使用。";
            if (name == type + "VirtualParameter") return $"通过内部子图计算{label}，作为可复用的虚拟参数。";
            if (name == type + "Result") return $"将连接的{label}作为当前子图的计算结果输出。";
            if (name == "Cached" + type) return $"按缓存模式保存并复用{label}，控制取值更新的时机。";
        }

        return name switch
        {
            "AimCS" => "根据瞄准角度、武器信息和蹲伏等输入调整角色的持枪与瞄准姿势。",
            "And" => "对多个布尔条件执行逻辑与，全部满足时输出 true。",
            "Or" => "对多个布尔条件执行逻辑或，任意条件满足时输出 true。",
            "Not" => "反转布尔条件，将 true 变为 false，或将 false 变为 true。",
            "AnimationPose" => "从动画片段的指定时间或帧采样一个姿势。",
            "Clip" => "播放动画片段，并按设置处理循环、倒放、根运动和动画事件。",
            "TimeControlledClip" => "使用输入时间控制动画片段的采样位置，可用于手动驱动播放进度。",
            "Blend1D" => "根据一个浮点参数，在一维混合空间中的动画姿势之间混合。",
            "Blend2D" => "根据 X、Y 两个参数，在二维混合空间中的动画姿势之间混合。",
            "VelocityBlend" => "根据速度参数混合输入动画，适合组织不同运动速度下的姿势。",
            "BodyGroup" => "对输入姿势应用模型部件组相关处理，由 Enabled 控制是否启用。",
            "BoneMask" => "提供指定的骨骼遮罩，用于限定动画混合或处理影响的骨骼范围。",
            "FixedWeightBoneMask" => "生成采用固定骨骼权重的遮罩。",
            "BoneMaskBlend" => "按混合权重在源骨骼遮罩和目标骨骼遮罩之间混合。",
            "BoneMaskSelector" => "根据 ID 选择骨骼遮罩，并可设置切换时的混合时间。",
            "BoneMaskSwitch" => "根据布尔条件在两个骨骼遮罩之间切换，并可平滑过渡。",
            "ChainLookat" => "调整骨骼链朝向输入目标，可用于头部或上半身注视目标。",
            "ClipSelector" => "根据内部条件选择要播放的动画片段分支。",
            "Comment" => "在画布中添加注释和说明，帮助组织节点。",
            "ConstBoneTarget" => "提供指向指定骨骼的固定目标。",
            "ConstFloat" => "输出配置的固定浮点数。",
            "ConstID" => "输出配置的固定标识符。",
            "CurrentSyncEventID" => "读取当前同步事件的标识符，供条件判断或动画选择使用。",
            "CurrentSyncEvent" => "读取当前同步事件的相关信息，具体内容由信息类型决定。",
            "DurationScale" => "调整输入动画的播放速度，使其时长匹配指定的目标时长。",
            "SpeedScale" => "按倍率调整输入动画的播放速度。",
            "EntryOverride" => "根据布尔条件指定状态机进入时使用的起始状态。",
            "EntryStateOverrideConditions" => "将入口条件映射到各个状态，用于选择状态机进入时的起始状态。",
            "EntryStateOverrideConduit" => "容纳入口覆盖条件图，用于按条件替换状态机的默认起始状态。",
            "ExternalGraph" => "使用外部提供的动画图输出，并提供备用姿势输入。",
            "ExternalPose" => "读取外部提供的动画姿势，供当前图使用。",
            "ReferencedGraph" => "引用另一个动画图资源并使用其输出，可配置备用姿势。",
            "FloatAngleMath" => "对角度值执行所选的角度运算。",
            "FloatClamp" => "将输入浮点数限制在配置的最小值与最大值之间。",
            "FloatComparison" => "按比较方式比较两个浮点数，并输出布尔结果。",
            "FloatCurveEvent" => "从匹配的动画曲线事件中读取浮点值，未匹配时使用默认值。",
            "FloatCurve" => "通过配置的曲线将输入浮点数映射为输出值。",
            "FloatEase" => "使用缓动曲线平滑跟随输入值，避免数值突然跳变。",
            "FloatMath" => "对浮点数执行所选算术运算，并可对结果取绝对值或取反。",
            "FloatRangeComparison" => "检查浮点数是否处于指定区间，并输出布尔结果。",
            "FloatRemap" => "将浮点数从输入区间映射到输出区间。",
            "FloatSelector" => "根据布尔条件选择配置的浮点值，并可对数值切换进行缓动。",
            "FloatSpring" => "使用弹簧频率和阻尼平滑跟随输入浮点数。",
            "FloatSwitch" => "根据布尔条件选择 true 或 false 对应的浮点值。",
            "FootEventCondition" => "检查动画中的脚部事件是否符合指定阶段条件。",
            "FootIK" => "使用左右脚目标调整脚部姿势，可用于脚部贴地或定位。",
            "FootstepEventID" => "读取按优先规则选中的脚步事件标识符。",
            "FootstepEventPercentageThrough" => "读取符合条件的脚步事件所处的进度比例。",
            "GlobalTransitionConduit" => "集中容纳当前状态机的公共转换规则，供多个源状态使用。",
            "GlobalTransition" => "定义当前状态机到指定目标状态的公共转换条件和过渡方式。",
            "GraphEventCondition" => "检查动画图事件是否符合配置的条件组合。",
            "IDBasedClipSelector" => "根据输入 ID 选择对应的动画片段分支，可连接备用姿势。",
            "IDBasedSelector" => "根据输入 ID 选择对应的姿势分支，可连接备用姿势。",
            "IDComparison" => "将输入 ID 与配置的标识符进行比较，输出布尔结果。",
            "IDEventCondition" => "按匹配规则检查指定的 ID 动画事件是否满足条件。",
            "IDEvent" => "读取按优先规则选中的动画事件 ID，未匹配时使用默认值。",
            "IDEventPercentageThrough" => "读取指定 ID 动画事件的进度比例。",
            "IDSelector" => "根据布尔条件选择配置的 ID，无条件匹配时使用默认 ID。",
            "IDSwitch" => "根据布尔条件选择 true 或 false 对应的 ID。",
            "IDToFloat" => "按配置的映射表将 ID 转换为浮点值。",
            "IsExternalGraphSlotFilled" => "检查指定的外部动画图插槽是否已填入动画图。",
            "IsExternalPoseSet" => "检查指定的外部姿势插槽是否已设置姿势。",
            "IsInactiveBranchCondition" => "判断当前计算分支是否处于非活动状态。",
            "IsTargetSet" => "检查输入目标是否已设置。",
            "LayerBlend" => "将基础姿势与多个动画层按层设置混合，输出最终姿势。",
            "LocalLayer" => "将输入姿势与权重、骨骼遮罩等设置组成一个动画层，供 LayerBlend 混合。",
            "OrientationWarp" => "根据目标方向或角度偏移调整输入动画的运动朝向。",
            "ParameterizedClipSelector" => "根据浮点参数及配置选择动画片段分支。",
            "ParameterizedSelector" => "根据浮点参数及配置选择姿势分支。",
            "PoseResult" => "将连接的动画姿势作为当前图的姿势结果输出。",
            "ReferencePose" => "提供骨架的参考姿势。",
            "RootMotionOverride" => "根据期望移动速度和朝向覆盖输入动画的根运动，并可限制速度。",
            "Scale" => "对输入姿势应用缩放相关处理，可通过骨骼遮罩和开关控制影响。",
            "SelectorCondition" => "汇集选择器各选项的布尔条件，供上层选择器选择分支。",
            "Selector" => "根据内部条件从多个姿势分支中选择一个。",
            "SnapWeapon" => "根据武器类别、类型和致盲程度，对输入姿势进行武器对齐相关调整。",
            "StateCompletedCondition" => "检查当前状态是否完成，供状态转换条件使用。",
            "StateLayerData" => "为当前状态提供动画层权重、根运动权重和骨骼遮罩。",
            "StateMachineLayer" => "将状态机输出及各状态的层数据组成动画层，供 LayerBlend 混合。",
            "StateMachine" => "运行内部状态机，按条件在状态之间切换并输出动画姿势。",
            "State" => "定义状态机中的一个状态，容纳动画子图并配置状态事件。",
            "SyncEventIndexCondition" => "检查同步事件索引是否满足指定的触发条件。",
            "TargetInfo" => "读取目标的指定信息，供其他节点计算或判断。",
            "TargetOffset" => "对输入目标应用配置的平移和旋转偏移。",
            "TargetPoint" => "从输入目标提取目标点位置。",
            "TargetSelector" => "根据目标位置、朝向及评分权重选择匹配的动画姿势分支。",
            "TargetWarp" => "调整输入动画的运动轨迹，使其匹配指定的世界空间目标。",
            "TimeCondition" => "按时间类型与比较方式检查时间条件，供状态转换等逻辑使用。",
            "TransitionConduit" => "连接指定的源状态和目标状态，容纳两者之间的转换条件图。",
            "TransitionEventCondition" => "检查动画转换事件或指定标记是否符合转换规则。",
            "Transition" => "定义状态转换的触发条件、混合时长、时间匹配和根运动混合方式。",
            "TwoBoneIK" => "通过两骨骼反向运动学调整输入姿势，使骨骼链末端接近目标。",
            "VariationConstBoneTarget" => "按当前变体配置提供指定骨骼的目标。",
            "VariationIDComparison" => "使用当前变体配置的 ID 比较规则，输出布尔结果。",
            "VectorCreate" => "构造向量，或用 X、Y、Z 输入替换已有向量的对应分量。",
            "VectorInfo" => "提取输入向量的指定信息，例如分量或长度。",
            "VectorNegate" => "将向量取反，得到方向相反的向量。",
            "ZeroPose" => "提供零姿势，作为姿势计算的基础输入。",
            "" when entry.ClassName == "CNmGraphDocNode" => "所有图节点的基础类型，提供名称、位置和子图等公共信息。",
            "Flow" => "带输入输出引脚的流程节点基础类型。",
            "StateMachineGraph" => "状态机图中状态与转换等节点的基础类型。",
            "ParameterBase" => "参数节点的基础类型，用于组织图参数。",
            "ControlParameter" => "外部控制参数的基础类型，供具体数值类型的参数节点使用。",
            "ParameterReference" => "参数引用节点的基础类型，用于读取已定义的参数。",
            "VirtualParameter" => "虚拟参数的基础类型，通过内部子图计算参数值。",
            "Result" => "子图结果节点的基础类型，用于标记子图的计算输出。",
            "LayerBase" => "动画层节点的基础类型，供具体的层节点使用。",
            "SelectorBase" => "动画分支选择器的基础类型。",
            "VariationData" => "保存节点在不同动画图变体下使用的配置数据。",
            _ => "此节点的作用尚未收录，可结合输入输出引脚和属性判断。"
        };
    }
}
