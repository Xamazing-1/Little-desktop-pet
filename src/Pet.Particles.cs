// 小小桌宠 · 粒子系统：爱心/标记/星光/云泡/热气的对象池与更新
// 小小桌宠 · 桌面宠物主程序
// 素材与动作来自 Wallpaper Engine 工程 3820189840 的图鲸鲸立绘。
// 编译：见 src\build.bat（.NET Framework 4.8 + csc，无需安装任何运行时之外的依赖）

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Microsoft.Win32;
using WF = System.Windows.Forms;
using SD = System.Drawing;

namespace XiaoxiaoZhuochong
{
    internal sealed partial class PetWindow
    {
        private void UpdateSparkle()
        {
            if (!IsVisible) return;
            if (state != St.Idle) return;
            if (hugButton != null && bubbleAlpha > 0.4) return;
            if (now < nextSparkle) return;
            nextSparkle = now.AddSeconds(1.6 + rnd.NextDouble() * 2.4);
            SpawnSparkle(1 + rnd.Next(2));
        }

        // -------------------------------------------------------- 抱玩偶

        // 粒子元素复用：爱心/标记/星光/云泡反复生成，元素本身从池里取，不再每次 new
        private TextBlock RentText()
        {
            TextBlock tb;
            if (txtPool.Count > 0) tb = txtPool.Pop();
            else { tb = new TextBlock(); tb.IsHitTestVisible = false; }
            return tb;
        }

        private System.Windows.Controls.Image RentImage()
        {
            System.Windows.Controls.Image im;
            if (imgPool.Count > 0) im = imgPool.Pop();
            else { im = new System.Windows.Controls.Image(); im.IsHitTestVisible = false; }
            im.Source = puff;
            return im;
        }

        private void SpawnHeart(int count)
        {
            for (int i = 0; i < count; i++)
            {
                TextBlock tb = RentText();
                tb.Text = rnd.Next(3) == 0 ? "♥" : "♡";
                tb.FontFamily = SymbolFont;
                tb.FontSize = 13 + rnd.Next(9);
                tb.FontWeight = FontWeights.Normal;
                tb.Foreground = HeartBrush;
                AddParticle(tb, 0.0);
            }
        }

        private void SpawnMark(string mark, int count)
        {
            for (int i = 0; i < count; i++)
            {
                TextBlock tb = RentText();
                tb.Text = mark;
                tb.FontFamily = MarkFont;
                tb.FontSize = 18 + rnd.Next(6);
                tb.FontWeight = FontWeights.Bold;
                tb.Foreground = MarkBrush;
                AddParticle(tb, 0.55);
            }
        }

        private void AddParticle(TextBlock tb, double spreadBias)
        {
            // 限流：粒子上限到了就不再生成（把已取出的元素还回池子），
            // 防止某个动作被反复触发时把 UI 线程拖死
            if (particles.Count >= MaxParticles)
            {
                tb.Text = "";
                txtPool.Push(tb);
                return;
            }
            double baseX = (Width - charW) * 0.5 + charW * 0.5;
            double baseY = charSize * 0.10;
            Particle p = new Particle();
            p.El = tb;
            p.X = baseX + (rnd.NextDouble() - 0.5) * charW * 0.30;
            p.Y = baseY + rnd.NextDouble() * charSize * 0.07;
            p.Vx = (rnd.NextDouble() - 0.5) * 12.0;
            p.Vy = 14.0 + rnd.NextDouble() * 18.0;
            p.Life = 1.2 + rnd.NextDouble() * 0.6;
            p.Age = 0;
            p.Ox = p.X;
            p.Oy = p.Y;
            p.Tt = new TranslateTransform(0, 0);
            tb.RenderTransform = p.Tt;
            Canvas.SetLeft(tb, p.X);
            Canvas.SetTop(tb, p.Y);
            tb.Opacity = 0.95;
            fx.Children.Add(tb);
            particles.Add(p);
        }

        // 通用的粒子（云朵、星光用，重力可关掉）
        private void AddParticleEl(FrameworkElement el, double x, double y, double vx, double vy, double life, double g)
        {
            if (particles.Count >= MaxParticles)
            {
                if (el is TextBlock) { ((TextBlock)el).Text = ""; txtPool.Push((TextBlock)el); }
                else if (el is System.Windows.Controls.Image) { ((System.Windows.Controls.Image)el).Source = null; imgPool.Push((System.Windows.Controls.Image)el); }
                return;
            }
            Particle p = new Particle();
            p.El = el;
            p.X = x;
            p.Y = y;
            p.Vx = vx;
            p.Vy = vy;
            p.Life = life;
            p.Age = 0;
            p.G = g;
            p.Ox = x;
            p.Oy = y;
            p.Tt = new TranslateTransform(0, 0);
            el.RenderTransform = p.Tt;
            el.Opacity = 0.0;
            Canvas.SetLeft(el, x);
            Canvas.SetTop(el, y);
            fx.Children.Add(el);
            particles.Add(p);
        }

        private double FxCenterX()
        {
            return (Width - charW) * 0.5 + charW * 0.5;
        }

        // 身边浮起一圈白云泡泡
        private void SpawnCloudRing(int count, double radiusScale)
        {
            if (puff == null) return;
            double cx = FxCenterX();
            double cy = charSize * 0.52;
            double rx = charW * 0.55 * radiusScale;
            double ry = charSize * 0.14 * radiusScale;
            for (int i = 0; i < count; i++)
            {
                double a = Math.PI * 2.0 * i / count + (rnd.NextDouble() - 0.5) * 0.25;
                System.Windows.Controls.Image img = RentImage();
                img.Width = img.Height = 12 + rnd.Next(9);
                double x = cx + Math.Cos(a) * rx - img.Width * 0.5;
                double y = cy + Math.Sin(a) * ry - img.Height * 0.5;
                AddParticleEl(img, x, y,
                    Math.Cos(a) * 22.0, Math.Sin(a) * 6.0 - 12.0,
                    1.9 + rnd.NextDouble() * 0.7, 0.0);
            }
        }

        // 细小星光
        private void SpawnSparkle(int count)        {
            for (int i = 0; i < count; i++)
            {
                TextBlock tb = RentText();
                tb.Text = SparkleGlyph[rnd.Next(SparkleGlyph.Length)];
                tb.FontFamily = SymbolFont2;
                tb.FontSize = 8 + rnd.Next(8);
                tb.FontWeight = FontWeights.Normal;
                tb.Foreground = SparkleBrush;
                double x = FxCenterX() - charW * 0.55 + rnd.NextDouble() * charW * 1.1;
                double y = charSize * 0.12 + rnd.NextDouble() * charSize * 0.62;
                AddParticleEl(tb, x, y,
                    (rnd.NextDouble() - 0.5) * 12.0, -5.0 - rnd.NextDouble() * 12.0,
                    2.4 + rnd.NextDouble() * 1.4, 0.0);
            }
        }

        // 吃饭时碗口升起的小云泡（热气）
        private void SpawnSteam(int count)
        {
            if (puff == null) return;
            for (int i = 0; i < count; i++)
            {
                System.Windows.Controls.Image img = new System.Windows.Controls.Image();
                img.Source = puff;
                img.Width = img.Height = 10 + rnd.Next(8);
                img.IsHitTestVisible = false;
                double x = FxCenterX() - 8 + (rnd.NextDouble() - 0.5) * charW * 0.22;
                double y = charSize * 0.58 + (rnd.NextDouble() - 0.5) * 6.0;
                AddParticleEl(img, x, y, (rnd.NextDouble() - 0.5) * 8.0, -16.0 - rnd.NextDouble() * 8.0,
                    1.4 + rnd.NextDouble() * 0.5, 0.0);
            }
        }

        private void UpdateParticles()
        {
            for (int i = particles.Count - 1; i >= 0; i--)
            {
                Particle p = particles[i];
                p.Age += dt;
                p.X += p.Vx * dt;
                p.Y -= p.Vy * dt;
                p.Vy += p.G * dt;
                // 变换替代 Canvas.Left/Top：只重绘、不重新布局，粒子再多也不会触发 arrange
                p.Tt.X = p.X - p.Ox;
                p.Tt.Y = p.Y - p.Oy;
                double fade = 1.0 - p.Age / p.Life;
                double inRamp = Math.Min(1.0, p.Age * 4.0);
                p.El.Opacity = Math.Max(0.0, Math.Min(1.0, fade * inRamp));
                if (p.Age >= p.Life)
                {
                    fx.Children.Remove(p.El);
                    TextBlock tb = p.El as TextBlock;
                    if (tb != null)
                    {
                        tb.Text = "";
                        if (txtPool.Count < 64) txtPool.Push(tb);
                    }
                    else
                    {
                        System.Windows.Controls.Image im = p.El as System.Windows.Controls.Image;
                        if (im != null)
                        {
                            im.Source = null;
                            if (imgPool.Count < 64) imgPool.Push(im);
                        }
                    }
                    particles.RemoveAt(i);
                }
            }
        }

        // -------------------------------------------------------- 气泡与闲聊

    }
}
