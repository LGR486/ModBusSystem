using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using LiveChartsCore;
using LiveChartsCore.SkiaSharpView;
using LiveChartsCore.SkiaSharpView.Painting;
using SkiaSharp;
using ModBusSystem.Helpers;
using ModBusSystem.DataBase;
using ModBusSystem.Models;
using ModBusSystem.Services;
using System.Windows.Input;

namespace ModBusSystem.ViewModels
{
    public class MainViewModel : ViewModelBase
    {
        #region IP配置相关属性
        private readonly DeviceConfig _cfg = new() { Ip = "127.0.0.1", Port = 502 };
        private IModbusService? _svc;
        private CancellationTokenSource? _pollCts;// 可取消的信号 里面有 .Token成员
        
        private string _ip = "127.0.0.1";
        public string Ip { get => _ip; set => Set(ref _ip, value); }
        private string _port = "502";
        public string Port { get => _port; set => Set(ref _port, value); }
        #endregion

        private int _failcount { get; set; } = 0;//连续失败计数器 用于自动重连

        #region 标志属性
        private bool _useTcp = true;//默认Tcp连接模式
        public bool UseTcp { get => _useTcp; set => Set(ref _useTcp, value); }

        private bool _isConnected;//连接状态
        public bool IsConnected { get => _isConnected; set => Set(ref _isConnected, value); }
        private bool _isDebug = false;// 协议调试标志
        public bool IsDebug { get => _isDebug; set => Set(ref _isDebug, value); }
        private bool _isReconnecting;// 自动重连标志
        public bool IsReconnecting { get => _isReconnecting; set => Set(ref _isReconnecting, value); }
        private volatile bool _isManualDisconnect = false;// 手动断开连接标志，避免自动重连
        private bool _isConnecting;// 连接中标志
        public bool IsConnecting { get => _isConnecting; set => Set(ref _isConnecting, value); }
        #endregion

        #region 数据存储相关属性
        public DataSQLite? Datasql = new();
        public DataLogs DataLogs { get; } = new DataLogs();
        private readonly Dictionary<string, double> _lastSavedValues = new Dictionary<string, double>();
        #endregion

        // ObservableCpllection<T>动态集合 添加删除刷新都会发出通知 且里面有数据列表 常用于实时显示数据
        public ObservableCollection<PointItem> Points { get; } = new();//点位集合
        public ObservableCollection<LogMessage> Logs { get; } = new();// ListBox绑定的就是Logs

        #region 下拉框属性
        public ObservableCollection<string> TagNames { get; } = new ObservableCollection<string>();//下拉列表 字符串集合
        private string _selectedTagName;// 列表当前选中的名字
        public string SelectedTagName
        {
            get => _selectedTagName;
            set { Set(ref _selectedTagName, value); /*UpdateChartTitle();*/ }
        }
        #endregion

        #region 图表属性
        public ObservableCollection<double> ChartValues { get; } = new ObservableCollection<double>();//图表数据集合
        public ObservableCollection<ISeries> Series { get; }//图表队列
        public Axis[] XAxes { get; set; }
        public Axis[] YAxes { get; set; }

        private string _chartTitle = "未指定点位";
        public string ChartTitle { get => _chartTitle; set => Set(ref _chartTitle, value); }

        private bool _isHistoryChart = false;// 历史曲线模式
        public bool IsHistoryChart
        {
            get => _isHistoryChart;
            set
            {
                Set(ref _isHistoryChart, value);
                UpdateChartTitle();// 更改了模式就更新标题,即使数值没变
            }
        }
        #endregion

        #region 命令属性
        public RelayCommand ConnectCmd { get; }
        public RelayCommand DisconnectCmd { get; }
        public RelayCommand WriteCmd { get; }
        public RelayCommand QueryHistoryCmd { get; }
        public RelayCommand ResumeRealTimeCmd { get; }
        #endregion

        #region 子窗口属性
        //private DebugWindow? _debugWindow; 已弃用调试子窗口
        #endregion
        public MainViewModel()
        {
            #region 动态集合初始化
            // 示例点位：保持寄存器 0..9，缩放0.1
            for (ushort i = 0; i < 10; i++)
                Points.Add(new PointItem { Name = $"压力{i}", Address = i, Scale = 0.1, Unit = "MPa" });
            foreach (var pt in Points)
                TagNames.Add(pt.Name);//填充下拉框名称
            SelectedTagName = TagNames.FirstOrDefault();//下拉框默认第一个
            #endregion

            #region 按钮绑定事件
            ConnectCmd = new RelayCommand(async _ => 
            {
                // 避免重复点击连接按钮导致多次连接尝试
                if (IsConnected || IsConnecting) return;
                IsConnecting = true;
                try
                {
                    await ConnectAsync();
                    if (IsConnected)
                    {
                        UpdateChartTitle();
                        StartPolling();
                    }
                }
                finally 
                {
                    IsConnecting = false;
                    CommandManager.InvalidateRequerySuggested(); // 强制刷新按钮状态
                }

            }, _ => !IsConnected && !IsReconnecting && !IsConnecting);
            DisconnectCmd = new RelayCommand(_ =>
            {
                // 连接时执行断开，重连时执行断开 (1,0)(0,1)(1,1) 所以条件是(0,0)
                if (!IsConnected && !IsReconnecting) return;// (0,0) => 非&&非
                Disconnect();
                AddLog("已手动断开连接");
            }, _ => true);
            WriteCmd = new RelayCommand(async p => await WriteAsync(p as PointItem), p => IsConnected && p is PointItem);
            QueryHistoryCmd = new RelayCommand(async _ =>
            {
                if (string.IsNullOrEmpty(SelectedTagName))
                {
                    AddLog("请先选择点位");
                    return;
                }

                // 切换到历史模式
                IsHistoryChart = true;

                // 查 SQLite（假设你的 DataReadAsync 返回历史记录列表）
                var list = await Datasql.DataReadAsync(SelectedTagName);

                Application.Current.Dispatcher.Invoke(() =>
                {
                    ChartValues.Clear();
                    // 按时间升序画曲线（从旧到新）
                    foreach (var r in list.OrderBy(x => x.RecordTime))
                    {
                        ChartValues.Add(r.Value);
                    }
                });

                AddLog($"已加载 {SelectedTagName} 历史曲线，共{list.Count}条");
            }, _ => true);
            ResumeRealTimeCmd = new RelayCommand(_ =>
            {
                IsHistoryChart = false;
                Application.Current.Dispatcher.Invoke(() => ChartValues.Clear());
                AddLog("已恢复实时曲线模式");
            });
            #endregion

            #region 日志属性绑定
            Datasql.Log += AddLog;
            DataLogs.Log += AddLog;
            #endregion

            #region 图表初始化
            Series = new ObservableCollection<ISeries>
            {
                new LineSeries<double>
                {
                    Name = "趋势",
                    Values = ChartValues,
                    Fill = null,
                    GeometrySize = 0,
                    Stroke = new SolidColorPaint(SKColors.Cyan,2)
                }
            };

            XAxes = new Axis[] { new Axis { LabelsPaint = new SolidColorPaint(SKColors.Gray) } };
            YAxes = new Axis[] { new Axis { LabelsPaint = new SolidColorPaint(SKColors.Gray) } };
            #endregion
        }


        #region 日志输出方法
        // 日志的固定写法 用户执行了操作 这里相关联的添加日志Application.Current.Dispatcher.Invoke(关联的操作)关联
        /// <summary>
        /// 输出操作信息 并给到保存日志队列
        /// </summary>
        /// <param name="s"></param>
        private void AddLog(string s)
        {
            string line = $"{DateTime.Now:HH:mm:ss.fff} {s}";
            // 添加保存日志文件内容 给到DataLogs的队列
            DataLogs.AddQueue(line);

            Application.Current.Dispatcher.Invoke(() =>
            {
                Logs.Add(new LogMessage
                {
                    Time = DateTime.Now.ToString("HH:mm:ss.fff"),
                    Content = s
                });
                if (Logs.Count > 300) Logs.RemoveAt(0);
            });
        }
        /// <summary>
        /// 输出调试信息 不保存到日志文件
        /// </summary>
        /// <param name="s"></param>
        private void DebugLog(string s, string type)
        {
            Application.Current.Dispatcher.Invoke(() =>
            {
                Logs.Add(new LogMessage
                {
                    Time = DateTime.Now.ToString("HH:mm:ss.fff"),
                    Type = type,
                    Content = s
                });
                if (Logs.Count > 300) Logs.RemoveAt(0);
            });
        }
        private void OnRxHandler(string rx)
        {
            if (IsDebug)
            {
                DebugLog($"{rx}", "RX");
            }
        }
        private void OnTxHandler(string tx)
        {
            if (IsDebug)
            {
                DebugLog($"{tx}", "TX");
            }
        }
        #endregion

        #region 图表更新方法
        /// <summary>
        /// 更新图表数据
        /// </summary>
        /// <param name="newValue"></param>
        private void UpdateChart(double newValue)
        {
            // 只有实时曲线模式才更新
            if (IsHistoryChart) return;

            Application.Current.Dispatcher.Invoke(() =>
            {
                ChartValues.Add(newValue);
                if (ChartValues.Count > 50)
                    ChartValues.RemoveAt(0);
            });
        }
        private void UpdateChartTitle()
        {
            string mode = IsHistoryChart ? "历史曲线" : "实时曲线";
            ChartTitle = $"{mode} - {SelectedTagName}";
        }
        #endregion

        #region 连接与轮询方法
        private async Task ConnectAsync()
        {
            _isManualDisconnect = false;
            try
            {
                _svc = ModbusFactory.Create(UseTcp);
                _svc.Log += AddLog;
                _svc.OnRxData += OnRxHandler;
                _svc.OnTxData += OnTxHandler;
                _cfg.Ip = Ip;
                _cfg.Port = int.TryParse(Port, out var p) ? p : 502;
                AddLog("尝试连接 " + _cfg.Ip + ":" + _cfg.Port);
                await _svc.ConnectAsync(_cfg);
                IsConnected = true;
                _failcount = 0;// 连接成功后重置连续失败计数器
                //UpdateChartTitle();// 轮询前更新图表标题
                //StartPolling();// 避免StartPolling()在ConnectAsync中重复调用，改为在ConnectCmd中调用
            }
            catch (Exception ex)
            {
                AddLog("连接失败: " + ex.Message);
                IsConnected = false;
            }
        }

        // 用户点击断开连接时调用，取消轮询线程并关闭底层通信资源
        private void Disconnect()
        {
            _isManualDisconnect = true;
            IsReconnecting = false;
            _pollCts?.Cancel();
            _failcount = 0;
            CloseConnection();
        }

        // 关闭底层通信资源，不杀轮询线程
        private void CloseConnection()
        {
            if (_svc != null) 
            {
                _svc.Log -= AddLog;
                _svc.OnRxData -= OnRxHandler;
                _svc.OnTxData -= OnTxHandler;
                try { _svc.Disconnect(); } catch { }
                try { _svc.Dispose(); } catch { }
                _svc = null;
            }

            IsConnected = false;
        }

        private void StartPolling()
        {
            if (_pollCts != null && !_pollCts.IsCancellationRequested) return;// 如果已经在轮询，就不再启动新的轮询任务
            _pollCts = new CancellationTokenSource();
            var token = _pollCts.Token;
            _ = Task.Run(async () => // 后台连续读取数据
            {

                while (!token.IsCancellationRequested && !_isManualDisconnect)//&& _svc?.IsConnected == true)//自动重连要注释掉
                {
                    try
                    {
                        if (_svc == null || !_svc.IsConnected)
                        {
                            throw new InvalidOperationException("通信服务未连接");
                        }
                        if (Points.Count > 0)
                        {
                            var start = Points.Min(p => p.Address);
                            var count = (ushort)(Points.Max(p => p.Address) - start + 1);
                            var regs = await _svc.ReadHoldingRegistersAsync(start, count, _cfg.SlaveId);
                            var recordsToSave = new List<HistoryRecord>(); // 准备要存库的数据
                            var now = DateTime.Now;
                            foreach (var pt in Points)
                            {
                                var idx = pt.Address - start;
                                if (idx >= 0 && idx < regs.Length)
                                {
                                    pt.Value = Math.Round(regs[idx] * pt.Scale, 2);// 保留两位小数
                                    if (pt.Name == SelectedTagName) // 如果是当前选中的点位，更新图表
                                    {
                                        UpdateChart(pt.Value);
                                    }
                                    double newValue = pt.Value;
                                    // 检查字典里有没有这个点位的历史值
                                    if (!_lastSavedValues.TryGetValue(pt.Name, out double lastValue))
                                    {
                                        // 第一次读到这个点，必定存库
                                        _lastSavedValues[pt.Name] = newValue;
                                        recordsToSave.Add(CreateRecord(pt, now));
                                    }
                                    else
                                    {
                                        // 比较差值：如果变化幅度大于 0.01（防止浮点数精度微调导致狂写）
                                        if (Math.Abs(newValue - lastValue) > 0.01)
                                        {
                                            _lastSavedValues[pt.Name] = newValue; // 更新缓存
                                            recordsToSave.Add(CreateRecord(pt, now));
                                        }
                                    }

                                }
                            }
                            // 2. 如果有变化的数据，批量存入 SQLite
                            if (recordsToSave.Count > 0)
                            {
                                await Datasql.DataWriteAsync(recordsToSave);
                            }
                        }

                    }
                    catch (Exception ex)
                    {
                        _failcount++;
                        if (_isManualDisconnect || token.IsCancellationRequested) break; // 用户手动断开连接时，不再尝试重连
                        if (_failcount <= 3)// 只报三次轮询异常警报
                        {
                            AddLog("轮询异常: " + ex.Message);
                        }
                        if (_failcount >= 3)// 第三次有警报，并且尝试重连
                        {
                            if(_isManualDisconnect || token.IsCancellationRequested) break;
                            AddLog($"连续失败 {_failcount} 次，尝试重连...");
                            IsReconnecting = true;
                            CloseConnection();
                            try
                            {
                                //await Task.Delay(3000);
                                await Task.Delay(3000, token);// 改为可取消的延时，避免在等待期间无法响应取消请求
                                await ConnectAsync();
                                //_failcount = 0;
                            }
                            // token 被取消时，退出循环，不再尝试重连
                            catch (OperationCanceledException) { break; }
                            //finally { IsReconnecting = false; }
                        }
                    }
                    try
                    {
                        //这里是设置了轮询的时间间隔 并且可取消 可在后台等待唤醒不空跑
                        await Task.Delay(_cfg.PollIntervalMs, token);//token参数 表可取消
                    }
                    catch (OperationCanceledException) { break; }
                }
            }, token);
        }
        #endregion

        // 辅助方法：生成历史记录对象
        private HistoryRecord CreateRecord(PointItem pt, DateTime time)
        {
            return new HistoryRecord
            {
                TagName = pt.Name,
                Address = pt.Address,
                Value = pt.Value,
                //RawValue = pt.RawValue,
                RecordTime = time.ToString("yyyy-MM-dd HH:mm:ss.fff")
            };
        }
        private async Task WriteAsync(PointItem pt)
        {
            if (pt == null || _svc == null) return;
            try
            {
                var raw = (ushort)Math.Round(pt.WriteValue / pt.Scale);
                await _svc.WriteSingleRegisterAsync(pt.Address, raw, _cfg.SlaveId);
                AddLog($"写寄存器[{pt.Address}]={raw} 成功");
            }
            catch (Exception ex)
            {
                AddLog("写失败: " + ex.Message);
            }
        }
    }
}