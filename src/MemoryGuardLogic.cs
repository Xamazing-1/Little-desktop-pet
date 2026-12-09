// 小小桌宠 · 内存软关闭的纯逻辑（不碰 WPF，可单测）
// 进程私有内存太高，或系统可用物理内存太低时，桌宠先缩起来；
// 连续几次都回到低水位后，再自己出来，不弹窗打扰。

using System;

namespace XiaoxiaoZhuochong
{
    internal static class MemoryGuardLogic
    {
        // 进程自己占用的私有内存：到高水位就软关闭，回到低水位才允许恢复。
        public const long SoftClosePrivateBytes = 360L * 1024 * 1024;
        public const long SoftRecoverPrivateBytes = 240L * 1024 * 1024;

        // 系统可用物理内存：低于这个值说明整机吃紧；回到较高水位才恢复。
        public const long SoftCloseAvailableBytes = 600L * 1024 * 1024;
        public const long SoftRecoverAvailableBytes = 1200L * 1024 * 1024;

        public const int RecoverStreak = 3;
        public const int CheckIntervalSeconds = 15;

        public static bool ShouldSoftClose(long privateBytes, long availableBytes)
        {
            if (privateBytes >= SoftClosePrivateBytes) return true;
            if (availableBytes > 0 && availableBytes <= SoftCloseAvailableBytes) return true;
            return false;
        }

        public static bool CanRecover(long privateBytes, long availableBytes)
        {
            if (privateBytes > SoftRecoverPrivateBytes) return false;
            if (availableBytes > 0 && availableBytes < SoftRecoverAvailableBytes) return false;
            return true;
        }

        public static bool ShouldRecover(int recoverStreak)
        {
            return recoverStreak >= RecoverStreak;
        }
    }
}
