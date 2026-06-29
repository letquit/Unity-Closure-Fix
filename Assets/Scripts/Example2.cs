using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 【实战验证】循环闭包陷阱 vs Struct Closure 修复。
/// 
/// 💡 教学定位：
/// 这是整个"10分钟优化"教程的"Aha Moment"——
/// 不仅证明了性能提升，更证明了正确性改善。
/// 许多开发者第一次意识到：手动管理上下文不仅是优化手段，
/// 更是比语言隐式闭包更安全的抽象方式。
/// </summary>
public class Example2 : MonoBehaviour
{
    // ═══════════════════════════════════════════
    // 演进路线（被注释的历史版本）
    // ═══════════════════════════════════════════
    
    // 阶段1: 原始 Lambda → 经典闭包陷阱 + 堆分配
    // private List<Action> actions = new List<Action>();
    
    // 阶段2: 非泛型 Closure → 消除闭包类但 context 装箱
    // private List<Closure> actions = new List<Closure>();
    
    // 阶段3: 泛型 Closure<int> → 零装箱 + 零闭包类分配 ✅
    // int 是值类型，内联存储在 struct 中，List 数组连续内存布局
    private List<Closure<int>> actions = new List<Closure<int>>();

    private void Start()
    {
        // ═══════════════════════════════════════════
        // ❌ 被注释的经典陷阱（Before）
        // ═══════════════════════════════════════════
        // for (int i = 0; i < 3; i++)
        // {
        //     // 🔴 C# 5+ 之前：所有 lambda 共享同一个 i 的引用
        //     //    输出: 3, 3, 3（循环结束后 i=3）
        //     // 🔴 C# 5+ 之后：foreach 变量每次迭代独立，
        //     //    但 for 循环的 i 仍然只有一个实例！
        //     //    输出依然是: 3, 3, 3
        //     actions.Add(() => Debug.Log(i));
        //
        //     // ✅ 传统修复：手动创建局部副本
        //     // 每个 temp 是独立的栈变量，lambda 捕获各自的副本
        //     // ⚠️ 代价：每次迭代分配一个闭包类 + 一个委托 = 2次堆分配
        //     int temp = i;
        //     actions.Add(() => Debug.Log(temp));
        // }
        // 
        // foreach (var action in actions)
        // {
        //     action();   // 无 temp 修复时: 3, 3, 3
        //                 // 有 temp 修复时: 0, 1, 2（但付出了 GC 代价）
        // }

        // ═══════════════════════════════════════════
        // ✅ Struct Closure 修复（After）
        // ═══════════════════════════════════════════
        for (int i = 0; i < 3; i++)
        {
            // 非泛型版本（被注释）：context 为 object → int 装箱
            // actions.Add(Closure.Create(value => Debug.Log(value), i));
            
            // ✅ 泛型版本：i 以 int 值类型直接拷贝进 Closure<int>.context
            // 
            // 💡 为什么这里没有闭包陷阱？
            // Closure<int>.Create 接收的是 TContext context（值参数），
            // i 在调用时被按值复制到 struct 字段中。
            // 每次迭代创建独立的 Closure<int> 实例，各自持有 i 的快照。
            // 这与 "int temp = i" 语义等价，但无需编译器生成闭包类。
            //
            // ⚠️ 注意：value => Debug.Log(value) 本身仍是 lambda，
            // 但它未捕获任何外部变量（value 是参数），
            // 编译器可将其优化为静态方法 + 缓存委托实例。
            // 若写成 value => Debug.Log($"{value}") 则可能触发字符串插值闭包。
            actions.Add(Closure<int>.Create(value => Debug.Log(value), i));
        }

        foreach (var action in actions)
        {
            // 输出: 0, 1, 2 ✅
            // 
            // 💡 性能特征：
            // - List<Closure<int>> 内部是连续的 struct 数组 → 缓存友好
            // - Invoke() 中的 is 模式匹配是唯一运行时开销
            // - 零闭包类分配、零装箱、零循环变量共享风险
            action.Invoke();
        }
    }
}