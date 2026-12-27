using System.Runtime.InteropServices;
using Silk.NET.OpenGLES;

namespace Engine.Graphics {
    /// <summary>
    /// 通用 Uniform Buffer Object (UBO) 实现
    /// 使用 std140 布局
    /// </summary>
    public class UniformBuffer<T> : GraphicsResource where T : unmanaged {
        public uint m_handle;
        public readonly int m_size;

        /// <summary>
        /// UBO 绑定点
        /// </summary>
        public int BindingPoint { get; }

        public unsafe UniformBuffer(int bindingPoint) {
            BindingPoint = bindingPoint;
            m_size = Marshal.SizeOf<T>();
            CreateBuffer();
        }

        unsafe void CreateBuffer() {
            m_handle = GLWrapper.GL.GenBuffer();
            // 走 GLWrapper BindBuffer 缓存：BindBufferBase 会同时更新 target 通用绑定点，
            // 与缓存口径一致（先 BindBuffer 记账，BindBufferBase 复绑同值）
            GLWrapper.BindBuffer(BufferTargetARB.UniformBuffer, (int)m_handle);
            GLWrapper.GL.BufferData(BufferTargetARB.UniformBuffer, (nuint)m_size, null, BufferUsageARB.DynamicDraw);
            GLWrapper.GL.BindBufferBase(BufferTargetARB.UniformBuffer, (uint)BindingPoint, m_handle);
        }

        /// <summary>
        /// 更新 UBO 数据
        /// </summary>
        public unsafe void Update(ref T data) {
            GLWrapper.BindBuffer(BufferTargetARB.UniformBuffer, (int)m_handle);
            fixed (T* ptr = &data) {
                GLWrapper.GL.BufferSubData(BufferTargetARB.UniformBuffer, 0, (nuint)m_size, ptr);
            }
        }

        /// <summary>
        /// 绑定到指定着色器的 uniform block
        /// </summary>
        public void BindToShader(uint programHandle, string blockName) {
            uint blockIndex = GLWrapper.GL.GetUniformBlockIndex(programHandle, blockName);
            if (blockIndex != uint.MaxValue) {
                GLWrapper.GL.UniformBlockBinding(programHandle, blockIndex, (uint)BindingPoint);
            }
        }

        public override void Dispose() {
            if (m_isDisposed) {
                return;
            }
            if (m_handle != 0) {
                GLWrapper.DeleteBuffer(BufferTargetARB.UniformBuffer, (int)m_handle);
                m_handle = 0;
            }
            base.Dispose();
        }

        public override int GetGpuMemoryUsage() => m_size;

        public override void HandleDeviceLost() {
            // 上下文已丢，句柄失效清零即可（Texture2D/JointTexture 同款；缓存由 InitializeCache 整体重置）
            m_handle = 0;
        }

        public override void HandleDeviceReset() {
            // 重建 buffer 并重新 BindBufferBase（绑定点 BindingPoint 不变，着色器侧 UniformBlockBinding 不用重挂）
            CreateBuffer();
        }
    }
}
