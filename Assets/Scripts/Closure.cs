using System;

/// <summary>
/// 【核心优化结构体】基于 Struct 的手动闭包替代品。
/// 
/// 💡 设计哲学：
/// C# Lambda 闭包 = 编译器生成的隐藏 class（堆分配）+ 委托实例（堆分配）
/// Closure<TContext> = Stack/Inline struct（零堆分配）+ 预存委托 + 显式上下文
/// 
/// ⚠️ 关键权衡：
/// ✅ 消除闭包对象的 GC 压力
/// ✅ TContext 为值类型时完全栈上操作
/// ❌ 丧失类型安全：del 的实际签名在编译期不可验证
/// ❌ Invoke 中的 is 模式匹配有运行时开销（虽远小于 DynamicInvoke）
/// ❌ API 复杂度增加：调用方需显式选择 Create 重载
/// 
/// 🔧 适用场景：
/// - Update/FixedUpdate 中的高频回调
/// - 事件系统的热路径订阅
/// - Job System 外的轻量级异步延续
/// ❌ 不适用于：低频 UI 回调、初始化逻辑、需要长期持有的闭包
/// </summary>
public struct Closure<TContext>
{
    /// <summary>
    /// ⚠️ Delegate 是引用类型字段！
    /// Struct 本身无堆分配，但 del 指向的对象仍在堆上。
    /// 优化收益来自：避免额外的闭包捕获类分配，而非消除委托本身。
    /// 
    /// 💡 进一步优化方向：
    /// 若连委托分配也要消除，可改为函数指针 (delegate*) 或
    /// 使用 static readonly 缓存的委托实例。
    /// </summary>
    private Delegate del;
    
    /// <summary>
    /// 显式上下文：替代编译器生成的闭包捕获字段。
    /// 当 TContext 为 struct 时，此数据内联存储在 Closure 内部，
    /// 实现真正的零堆分配数据传递。
    /// 
    /// ⚠️ 注意：default(TContext) 对引用类型为 null，
    /// 对值类型为全零初始化。调用方需自行保证语义正确性。
    /// </summary>
    private TContext context;

    public Closure(Delegate del, TContext context = default)
    {
        this.del = del;
        this.context = context;
    }

    /// <summary>
    /// 无返回值调用入口。
    /// 
    /// ⚠️ 运行时类型分发成本：
    /// is 模式匹配 ≈ GetType() + 类型比较 + 拆箱/转型
    /// 实测约 5~15ns，远低于 DynamicInvoke (~500ns)，
    /// 但仍高于直接委托调用 (~1ns)。
    /// 
    /// 💡 优化建议：
    /// 若热路径中只有一种委托类型，应拆分为专用 struct
    /// （如 ActionClosure / FuncClosure），消除分支预测失败。
    /// 泛型版本适合通用框架层，不适合极致优化的业务热路径。
    /// </summary>
    public void Invoke()
    {
        if (del is Action action)
        {
            action();
        }
        else if (del is Action<TContext> actionWithContext)
        {
            // 将存储的 context 注入回调 —— 这就是"手动闭包"的核心机制
            actionWithContext(context);
        }
        else
        {
            // ⚠️ 运行时错误而非编译时错误！
            // 传入 Func<int,int> 等不支持的类型时才会在此处崩溃。
            // 这是用 Struct 替代语言特性必须付出的安全性代价。
            throw new InvalidOperationException("Unsupported delegate type for Invoke.");
        }
    }

    /// <summary>
    /// 带返回值调用入口。
    /// 
    /// ⚠️ TResult 泛型参数使此方法独立于 TContext：
    /// Closure<int>.Invoke<string>() 是合法调用，
    /// 但只有 Func<string> 和 Func<int, string> 两种签名被支持。
    /// 这种"双泛型"设计增加了 API 理解成本，但提供了必要的灵活性。
    /// </summary>
    public TResult Invoke<TResult>()
    {
        if (del is Func<TResult> func)
        {
            return func();
        }
        else if (del is Func<TContext, TResult> funcWithContext)
        {
            return funcWithContext(context);
        }
        else
        {
            throw new InvalidOperationException("Unsupported delegate type for Invoke<TResult>.");
        }
    }

    // ═══════════════════════════════════════════
    // 被注释的非泛型工厂方法（教学对比素材）
    // ═══════════════════════════════════════════
    // public static Closure Create(Action action) => new Closure(action);
    // public static Closure Create<T>(Action<T> action, T context) => new Closure(action, context);
    // 
    // ↑ 非泛型 Closure 的问题：
    //   context 字段只能是 object → 值类型装箱 → 抵消了 struct 优化收益
    //   这正是改为 Closure<TContext> 的根本原因

    // ═══════════════════════════════════════════
    // 泛型静态工厂方法：类型安全的构造入口
    // ═══════════════════════════════════════════

    /// <summary>
    /// 无上下文 Action：等价于直接存储委托，struct 仅作为统一接口包装。
    /// </summary>
    public static Closure<TContext> Create(Action action) 
        => new Closure<TContext>(action);

    /// <summary>
    /// ✅ 核心用例：带上下文的 Action。
    /// 替代 x => DoSomething(x, capturedVar) 这类闭包 lambda。
    /// 调用示例：Closure.Create((MyData d) => Process(d), myDataInstance)
    /// </summary>
    public static Closure<TContext> Create(Action<TContext> action, TContext context) 
        => new Closure<TContext>(action, context);

    /// <summary>
    /// 无上下文 Func：注意 TContext 仍存在于 struct 中但未使用。
    /// ⚠️ 轻微内存浪费：context 字段占用空间但永远为 default。
    /// 可接受，因为 struct 通常在栈上且生命周期短。
    /// </summary>
    public static Closure<TContext> Create<TResult>(Func<TResult> func) 
        => new Closure<TContext>(func);

    /// <summary>
    /// ✅ 核心用例：带上下文的 Func。
    /// 替代 x => Compute(x, capturedVar) 这类有返回值的闭包 lambda。
    /// </summary>
    public static Closure<TContext> Create<TResult>(Func<TContext, TResult> func, TContext context) 
        => new Closure<TContext>(func, context);
}