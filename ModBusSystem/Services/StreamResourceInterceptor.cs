using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Modbus.IO;
using System.IO;

namespace ModBusSystem.Services
{
    /// <summary>
    /// 拦截Stream资源的读写操作，允许在数据发送和接收时执行自定义逻辑
    /// </summary>
    public class StreamResourceInterceptor : IStreamResource // 重写接口
    {
        private readonly Stream _stream;
        private readonly Action<byte[]> _onWrite;
        private readonly Action<byte[]> _onRead;
        private List<byte> _buffer = new List<byte>();
        /// <summary>
        /// 处理接收到的数据，提取完整的Modbus帧
        /// </summary>
        /// <param name="newData"></param>
        /// <returns></returns>
        public List<byte[]> ProcessReceivedData(byte[] newData)
        {
            List<byte[]> completeFrames = new List<byte[]>();
            _buffer.AddRange(newData);

            while (true)
            {
                if (_buffer.Count < 6) break;
                int length = _buffer[4] << 8 | _buffer[5];
                int totalFrameLenth = 6 + length;

                if (_buffer.Count >= totalFrameLenth)
                {
                    byte[] completeFrame = _buffer.GetRange(0, totalFrameLenth).ToArray();
                    completeFrames.Add(completeFrame);

                    _buffer.RemoveRange(0, totalFrameLenth);
                }
                else
                {
                    break;
                }
            }
            return completeFrames;
        }

        public StreamResourceInterceptor(Stream stream, Action<byte[]> onWrite, Action<byte[]> onRead)
        {
            _stream = stream;
            _onWrite = onWrite;
            _onRead = onRead;
        }
        public int InfiniteTimeout => Timeout.Infinite;
        public int ReadTimeout { get; set; } = 1000;
        public int WriteTimeout { get; set; } = 1000;

        public void DiscardInBuffer() { _stream.Flush(); }

        public int Read(byte[] buffer, int offset, int count)
        {
            int readCount = _stream.Read(buffer, offset, count);
            if (readCount > 0)
            {
                var actualRead = new byte[readCount];
                Array.Copy(buffer, offset, actualRead, 0, readCount);
                var completeFrames = ProcessReceivedData(actualRead);
                foreach(var frame in completeFrames)
                {
                    _onRead?.Invoke(actualRead);
                }
            }
            return readCount;
        }

        public void Write(byte[] buffer, int offset, int count)
        {
            var actualWrite = new byte[count];
            Array.Copy(buffer, offset, actualWrite, 0, count);
            // 拦截发出的真实报文
            _onWrite?.Invoke(actualWrite);

            _stream.Write(buffer, offset, count);
            _stream.Flush();
        }

        public void Dispose() { _stream?.Dispose(); }
    }
}

