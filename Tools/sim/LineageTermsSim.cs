using System;
using Chinese_Name.utils;

namespace SuccessionSim
{
    internal static partial class Program
    {
        /// <summary>
        /// 谱系层标签用的《尔雅》九族称谓。这些词是写死的古典词，不翻译，
        /// 但要保证：焦点是本世、往上数到鼻祖、往下数到耳孙，越界时不留空标签。
        /// </summary>
        private static void RunLineageTermsScenarios()
        {
            Check("层标签·本世", LineageTerms.Layer(0) == "本世");
            Check("层标签·父", LineageTerms.Layer(-1) == "父");
            Check("层标签·祖父", LineageTerms.Layer(-2) == "祖父");
            Check("层标签·曾祖", LineageTerms.Layer(-3) == "曾祖");
            Check("层标签·鼻祖", LineageTerms.Layer(-9) == "鼻祖");
            Check("层标签·子", LineageTerms.Layer(1) == "子");
            Check("层标签·孙", LineageTerms.Layer(2) == "孙");
            Check("层标签·玄孙", LineageTerms.Layer(4) == "玄孙");
            Check("层标签·耳孙", LineageTerms.Layer(9) == "耳孙");
            Check("层标签·越界往上退回首代说法", LineageTerms.Layer(-10) == "上 10 代");
            Check("层标签·越界往下退回代说法", LineageTerms.Layer(12) == "下 12 代");
            Check("世代称谓·零为空", LineageTerms.Absolute(0) == string.Empty);
            Check("世代称谓·负数为空", LineageTerms.Absolute(-3) == string.Empty);
            Check("世代称谓·一世即始祖", LineageTerms.Absolute(1) == "始祖");
            Check("世代称谓·二世起写第几世", LineageTerms.Absolute(7) == "第七世");
            Check("世代称谓·大数不失真", LineageTerms.Absolute(120) == "第一百二十世");
        }
    }
}
