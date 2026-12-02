// 小小桌宠 · 状态枚举

using System;

namespace XiaoxiaoZhuochong
{
    internal enum St
    {
        Idle, Pet, PinchL, PinchR, Annoyed1, Annoyed2, Annoyed3,
        Crying, AskHug, Hug, FeedBase, FeedReady, Chew, Study, Toy, Walk,
        SitDown, SitIdle, SitUp
    }

    internal enum Zone { Move, Head, CheekL, CheekR }
}
