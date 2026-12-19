using ModBusSystem.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;


namespace ModBusSystem.Services
{
    public interface IModbusService : IDisposable
    {
        bool IsConnected { get; }
        event Action<string> Log;
        event Action<string> OnTxData;
        event Action<string> OnRxData;

        Task ConnectAsync(DeviceConfig cfg, CancellationToken ct = default);
        void Disconnect();

        Task<ushort[]> ReadHoldingRegistersAsync(ushort start, ushort count, byte slaveId);
        Task<ushort[]> ReadInputRegistersAsync(ushort start, ushort count, byte slaveId);
        Task WriteSingleRegisterAsync(ushort addr, ushort value, byte slaveId);
        Task WriteMultipleRegistersAsync(ushort start, ushort[] values, byte slaveId);

    }
}
