using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace ModBusSystem.DataBase
{
    /// <summary>
    /// 数据库服务接口，定义了数据库服务的基本操作和事件。
    /// </summary>
    public interface IDataBaseService : IDisposable
    {
        event Action<string> Log;// 事件，用于记录日志信息，参数为日志内容。
        void ClearData();
    }
}
