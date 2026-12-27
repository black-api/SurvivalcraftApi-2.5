using Engine.Media;

namespace Engine.Graphics {
    public class FontBatch2D : BaseFontBatch {
        // 锚定文本单遍扫描的每行墨宽缓冲：Clear 保容量跨调用复用，零分配
        readonly List<float> m_lineInkWidths = [];

        public FontBatch2D() {
            Font = BitmapFont.DebugFont;
            DepthStencilState = DepthStencilState.None;
            RasterizerState = RasterizerState.CullNoneScissor;
            BlendState = BlendState.AlphaBlend;
            SamplerState = SamplerState.LinearClamp;
        }

        public void QueueBatch(FontBatch2D batch, Matrix? matrix = null, Color? color = null) {
            int count = TriangleVertices.Count;
            TriangleVertices.AddRange(batch.TriangleVertices);
            for (int i = 0; i < batch.TriangleIndices.Count; i++) {
                TriangleIndices.Add(batch.TriangleIndices[i] + count);
            }
            if (matrix.HasValue
                && matrix != Matrix.Identity) {
                TransformTriangles(matrix.Value, count);
            }
            if (color.HasValue
                && color != Color.White) {
                TransformTrianglesColors(color.Value, count);
            }
        }

        public void QueueText(string text, Vector2 position, float depth, Color color, TextAnchor anchor = TextAnchor.Default) {
            QueueText(
                text,
                position,
                depth,
                color,
                anchor,
                Vector2.One,
                Vector2.Zero
            );
        }

        public void QueueText(string text,
            Vector2 position,
            float depth,
            Color color,
            TextAnchor anchor,
            Vector2 scale,
            Vector2 spacing = default,
            float angle = 0f) {
            // 锚定文本单遍扫描：一次过出每行墨宽（X 锚）与行数（Y 锚），替代整段 1 次 + 每行 1 次
            // 共 2N 次全文重扫 MeasureText（每 widget 每帧、每字符 kerning 字典查找）；
            // 结果存复用缓冲 m_lineInkWidths，循环内按行序取用
            Vector2 vector5 = spacing + Font.Spacing;
            int lineCount = 1;
            if (anchor != 0) {
                lineCount = ScanLineInkWidths(text, scale, spacing, vector5);
            }
            // Y 锚=行盒高（行数×行高，与 Font.MeasureText 整段 Y 口径一致；Y 行盒属布局语义不扣字距）
            float totalHeight = lineCount * (Font.GlyphHeight + vector5.Y) * (scale.Y * Font.Scale);
            float yOffset = 0f;
            if ((anchor & TextAnchor.VerticalCenter) != 0) {
                yOffset = -totalHeight / 2f;
            }
            else if ((anchor & TextAnchor.Bottom) != 0) {
                yOffset = -totalHeight;
            }
            Vector2 vector;
            Vector2 vector2;
            Vector2 vector3;
            Vector2 vector4;
            if (angle != 0f) {
                vector = new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                vector2 = position + new Vector2(0f - vector.Y, vector.X) * yOffset;
                vector3 = vector * (scale.X * Font.Scale);
                vector4 = new Vector2(0f - vector.Y, vector.X) * (scale.Y * Font.Scale);
            }
            else {
                vector = new Vector2(1f, 0f);
                vector2 = position + new Vector2(0f, 1f) * yOffset;
                vector3 = new Vector2(scale.X * Font.Scale, 0f);
                vector4 = new Vector2(0f, scale.Y * Font.Scale);
            }
            vector2 += 0.5f * (vector3 * vector5.X + vector4 * vector5.Y);
            int num = 0;
            int num2 = 0;
            for (int i = 0; i <= text.Length; i++) {
                if (i >= text.Length
                    || text[i] == '\n') {
                    Vector2 vector6 = vector2;
                    vector6 += num * (Font.GlyphHeight + vector5.Y) * vector4;
                    if (anchor != 0) {
                        // X 锚基于墨迹宽（扫描时已按 CalculateTextOffset 口径扣调用方字距）
                        float ink = m_lineInkWidths[num];
                        if ((anchor & TextAnchor.HorizontalCenter) != 0) {
                            vector6 += -ink / 2f * vector;
                        }
                        else if ((anchor & TextAnchor.Right) != 0) {
                            vector6 += -ink * vector;
                        }
                    }
                    if ((anchor & TextAnchor.DisableSnapToPixels) == 0) {
                        vector6 = Vector2.Round(vector6);
                    }
                    QueueLine(
                        text,
                        num2,
                        i,
                        depth,
                        color,
                        vector5.X,
                        vector6,
                        vector3,
                        vector4
                    );
                    num++;
                    num2 = i + 1;
                }
            }
        }

        // 单遍扫描每行墨宽与行数（Font.MeasureText 逐行 X 同口径：非跳过字符 glyph 宽−kerning+spacing
        // 累加、行尾字符 kerning 记 0；返回前按 CalculateTextOffset 口径扣调用方字距）。
        // 行数即整段 MeasureText Y 口径（行数×行高）
        int ScanLineInkWidths(string text, Vector2 scale, Vector2 spacing, Vector2 spacingFull) {
            m_lineInkWidths.Clear();
            float scaleX = scale.X * Font.Scale;
            float ink = 0f;
            int lineCount = 1;
            for (int i = 0; i < text.Length; i++) {
                char c = text[i];
                if (c == '\n') {
                    m_lineInkWidths.Add(ink * scaleX - spacing.X);
                    lineCount++;
                    ink = 0f;
                    continue;
                }
                if (c == '\r'
                    || c == '\u200b') {
                    continue;
                }
                if (c == '\u00a0') {
                    c = ' ';
                }
                BitmapFont.Glyph glyph = Font.GetGlyph(c);
                float kerning = i + 1 < text.Length && text[i + 1] != '\n' ? Font.GetKerning(c, text[i + 1]) : 0f;
                ink += glyph.Width - kerning + spacingFull.X;
            }
            m_lineInkWidths.Add(ink * scaleX - spacing.X);
            return lineCount;
        }

        public void Flush(bool clearAfterFlush = true) {
            Flush(Vector4.One, clearAfterFlush);
        }

        public void Flush(Vector4 color, bool clearAfterFlush = true) {
            Flush(PrimitivesRenderer2D.ViewportMatrix(), color, clearAfterFlush);
        }

        void QueueLine(string text,
            int begin,
            int end,
            float depth,
            Color color,
            float fullSpacing,
            Vector2 corner,
            Vector2 right,
            Vector2 down) {
            Vector2 vector = corner;
            for (int i = begin; i < end; i++) {
                char c = text[i];
                if (c != '\r'
                    && c != '\u200b') {
                    if (c == '\u00a0') {
                        c = ' ';
                    }
                    BitmapFont.Glyph glyph = Font.GetGlyph(c);
                    if (!glyph.IsBlank) {
                        Vector2 vector2 = right * (glyph.TexCoord2.X - glyph.TexCoord1.X) * Font.Texture.Width;
                        Vector2 vector3 = down * (glyph.TexCoord2.Y - glyph.TexCoord1.Y) * Font.Texture.Height;
                        Vector2 vector4 = right * glyph.Offset.X + down * glyph.Offset.Y;
                        Vector2 vector5 = vector + vector4;
                        Vector2 vector6 = vector5 + vector2;
                        Vector2 vector7 = vector5 + vector3;
                        Vector2 vector8 = vector5 + vector2 + vector3;
                        int count = TriangleVertices.Count;
                        TriangleVertices.Count += 4;
                        TriangleVertices.Array[count] = new VertexPositionColorTexture(
                            new Vector3(vector5.X, vector5.Y, depth),
                            color,
                            new Vector2(glyph.TexCoord1.X, glyph.TexCoord1.Y)
                        );
                        TriangleVertices.Array[count + 1] = new VertexPositionColorTexture(
                            new Vector3(vector6.X, vector6.Y, depth),
                            color,
                            new Vector2(glyph.TexCoord2.X, glyph.TexCoord1.Y)
                        );
                        TriangleVertices.Array[count + 2] = new VertexPositionColorTexture(
                            new Vector3(vector8.X, vector8.Y, depth),
                            color,
                            new Vector2(glyph.TexCoord2.X, glyph.TexCoord2.Y)
                        );
                        TriangleVertices.Array[count + 3] = new VertexPositionColorTexture(
                            new Vector3(vector7.X, vector7.Y, depth),
                            color,
                            new Vector2(glyph.TexCoord1.X, glyph.TexCoord2.Y)
                        );
                        int count2 = TriangleIndices.Count;
                        TriangleIndices.Count += 6;
                        TriangleIndices.Array[count2] = count;
                        TriangleIndices.Array[count2 + 1] = count + 1;
                        TriangleIndices.Array[count2 + 2] = count + 2;
                        TriangleIndices.Array[count2 + 3] = count + 2;
                        TriangleIndices.Array[count2 + 4] = count + 3;
                        TriangleIndices.Array[count2 + 5] = count;
                    }
                    float num = i < text.Length - 1 ? Font.GetKerning(c, text[i + 1]) : 0f;
                    vector += right * (glyph.Width - num + fullSpacing);
                }
            }
        }
    }
}