using System;
using UnityEngine;

/// <summary>
/// 自定义委托类型：签名等价于 Func<int, int, int>。
/// 
/// 💡 教学意图：
/// 展示自定义 delegate 与泛型 Func/Action 的互操作性。
/// 在性能敏感场景中，自定义 delegate 可避免泛型实例化的 IL2CPP 膨胀，
/// 但在本例中两者行为完全相同，选择纯属风格偏好。
/// 
/// ⚠️ 性能基线标记：
/// 委托本身是引用类型（class），每次 new 或 lambda 捕获都会产生堆分配。
/// 这是后续 Struct-based Closure 优化的核心靶点。
/// </summary>
public delegate int Operation(int a, int b);

public class Example : MonoBehaviour
{
    /// <summary>
    /// ⚠️ 字段初始化器中的 new Calculator()：
    /// 在 MonoBehaviour 中，这会在序列化/反序列化时执行两次
    /// （一次构造，一次 Deserialize），可能导致意外副作用。
    /// 推荐改为 Awake() 中初始化或使用 [SerializeField] + Inspector 赋值。
    /// </summary>
    private Calculator calculator = new Calculator();

    private void Start()
    {
        // ═══════════════════════════════════════════
        // 场景 A：单播委托（被注释的原始版本）
        // ═══════════════════════════════════════════
        // Operation op = calculator.Add;
        // int result = op(1, 2);
        // Debug.Log(result);  // Output: 3 (Add: 1+2)
        // 
        // ✅ 无闭包捕获 → 零堆分配（方法组转换复用缓存委托）
        // ✅ 直接调用 → 无反射开销

        // ═══════════════════════════════════════════
        // 场景 B：多播委托（当前生效版本）
        // ═══════════════════════════════════════════
        Operation op = calculator.Add;
        op += calculator.Subtract;
        // ⚠️ 多播委托的 Invoke 语义：
        // 所有方法依次执行，但只有最后一个方法的返回值被保留。
        // Add(1,2)=3 的结果被丢弃，Subtract(1,2)=-1 成为最终结果。
        // 这是 C# 语言规范行为，非 bug，但极易引发逻辑错误。
        // 
        // ⚠️ 堆分配：op += 创建新的 MulticastDelegate 实例
        // （原 op 和新委托合并为新对象，旧 op 变为 GC 垃圾）

        // ═══════════════════════════════════════════
        // 场景 C：Lambda 闭包 vs 方法组转换
        // ═══════════════════════════════════════════
        
        // 🔴 闭包捕获：x => Debug.Log(x)
        // 编译器生成隐藏类 <>c__DisplayClass 来存储捕获变量。
        // 即使此处未捕获外部变量（仅参数 x），lambda 本身仍可能
        // 分配委托实例（取决于编译器缓存策略）。
        // 若捕获了局部变量 → 必定堆分配闭包对象 + 委托对象。
        Action<int> print = x => Debug.Log(x);
        // ⚠️ 注意：此变量声明后从未被使用！
        // 这可能是教程故意留下的"待优化项"，或是遗漏的演示代码。

        // ✅ 方法组转换：calculator.Add → 无闭包、无额外分配
        // Func<int,int,int> 与 Operation 签名兼容，可直接赋值。
        // 对比上方 lambda，这是零分配的等效写法。
        Func<int, int, int> add = calculator.Add;

        // 🔴 又一个 lambda：x => x > 0
        // Predicate<T> 是 Func<T, bool> 的语义别名。
        // 同样存在潜在的委托分配问题。
        // ⚠️ 此变量也未被使用——进一步证实这是待优化素材。
        Predicate<int> isPositive = x => x > 0;

        // 多播委托调用：返回 Subtract(1,2) = -1
        int result = op(1, 2);
        Debug.Log(result);  // Output: -1

        // ═══════════════════════════════════════════
        // 场景 D：DynamicInvoke —— 性能灾难区
        // ═══════════════════════════════════════════
        foreach (Delegate d in op.GetInvocationList())
        {
            try
            {
                // 🔴🔴🔴 三重性能惩罚：
                // 1. GetInvocationList() → 分配 Delegate[] 数组
                // 2. DynamicInvoke() → 参数装箱 (int→object) × 2
                // 3. DynamicInvoke() → 运行时反射查找 + 安全验证
                // 
                // 实测开销：DynamicInvoke 比直接调用慢 100~500 倍。
                // 在热路径（Update/ FixedUpdate）中使用等于自杀。
                // 
                // ✅ 正确做法：已知委托类型时直接强转调用
                //   ((Operation)d)(3, 4)
                // 或使用泛型约束避免装箱。
                Debug.Log($"{d.Method.Name} result: {d.DynamicInvoke(3, 4)}");
            }
            catch (Exception ex)
            {
                // ⚠️ DynamicInvoke 会将目标方法的异常包装为 TargetInvocationException
                // 此处捕获的是包装后的异常，ex.InnerException 才是真实错误。
                // 这也是 DynamicInvoke 的隐性成本之一：异常处理链变长。
                Debug.Log($"Exception in {d.Method.Name}: {ex.Message}");
            }
        }
    }
}

/// <summary>
/// 纯计算类：无状态、无捕获。
/// 
/// 💡 设计意图：
/// 提供"无闭包"的方法组转换基准。
/// 后续优化教程可能会将其改为 struct 以消除引用类型开销，
/// 或添加状态字段以演示 Struct-based Closure 如何替代 class 闭包。
/// </summary>
public class Calculator 
{
    public int Add(int x, int y) => x + y;
    public int Subtract(int x, int y) => x - y;
}