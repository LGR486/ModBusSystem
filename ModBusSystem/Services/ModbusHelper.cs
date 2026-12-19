using System;
using System.Collections.Generic;
using System.Linq;
using System.Printing.IndexedProperties;
using System.Text;
using System.Threading.Tasks;

namespace ModBusSystem.Services
{
    public static class ModbusHelper
    {
        /// <summary>
        /// 将字节数组转换为十六进制字符串
        /// </summary>
        /// <param name="bytes"></param>
        /// <returns></returns>
        public static string BytesToHexString(byte[] bytes)
        {
            if(bytes == null || bytes.Length == 0)
            {
                return string.Empty;
            }
            StringBuilder sb = new StringBuilder();
            foreach (byte b in bytes)
            {
                sb.Append(b.ToString("X2")+" ");
            }
            return sb.ToString().Trim();
        }
        /// <summary>
        /// 将十六进制字符串转换为字节数组
        /// </summary>
        /// <param name="hex"></param>
        /// <returns></returns>
        /// <exception cref="ArgumentException"></exception>
        public static byte[] HexStringToBytes(string hex)
        {
            hex = hex.Replace(" ", "").Replace("\r", "").Replace("\n", "");
            if(hex.Length % 2 != 0) 
            {
                throw new ArgumentException("十六进制字符串长度必须是偶数");
            }

            byte[] bytes = new byte[hex.Length / 2];
            for (int i = 0; i < bytes.Length; i+=2)
            {
                bytes[i/2] = Convert.ToByte(hex.Substring(i, 2), 16);
            }
            return bytes;
        }
        /// <summary>
        /// 将两个16位寄存器转换为32位浮点数
        /// </summary>
        /// <param name="regHigh"></param>
        /// <param name="reglow"></param>
        /// <param name="isBigEndian"></param>
        /// <returns></returns>
        public static float RegistersToFloat(ushort regHigh,ushort reglow,bool isBigEndian = true)
        {
            byte[] bytes = new byte[4];
            if (isBigEndian)// ABCD
            {
                bytes[0] = (byte)(regHigh >> 8);
                bytes[1] = (byte)(regHigh & 0xFF);
                bytes[2] = (byte)(reglow >> 8);
                bytes[3] = (byte)(reglow & 0xFF);
            }
            else// CDAB
            {
                bytes[0] = (byte)(reglow & 0xFF);
                bytes[1] = (byte)(reglow >> 8);
                bytes[2] = (byte)(regHigh & 0xFF);
                bytes[3] = (byte)(regHigh >> 8);
            }
            return BitConverter.ToSingle(bytes, 0);
        }
    }
}
