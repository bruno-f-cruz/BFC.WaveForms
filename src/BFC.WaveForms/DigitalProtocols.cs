using System;
using System.ComponentModel;
using System.Reactive.Concurrency;
using System.Reactive.Disposables;
using System.Reactive.Linq;
using System.Threading.Tasks;
using Bonsai;
using WaveForms.Net;

namespace BFC.WaveForms
{
    internal static class ProtocolHelper
    {
        /// <summary>Runs <paramref name="work"/> off-thread; reports a timeout if it exceeds <paramref name="timeout"/> seconds (0 disables).</summary>
        public static async Task<(bool TimedOut, T Value)> RunAsync<T>(Func<T> work, double timeout)
        {
            var task = Task.Run(work);
            if (timeout > 0)
            {
                var done = await Task.WhenAny(task, Task.Delay(TimeSpan.FromSeconds(timeout))).ConfigureAwait(false);
                if (done != task)
                {
                    task.ContinueWith(t => { var _ = t.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                    return (true, default!);
                }
            }
            return (false, await task.ConfigureAwait(false));
        }
    }

    /// <summary>The result of a <see cref="DigitalSpi"/> transfer.</summary>
    public readonly struct SpiResult
    {
        /// <summary>Initializes a new instance of the <see cref="SpiResult"/> struct.</summary>
        public SpiResult(byte[] request, byte[] response, bool timedOut)
        {
            Request = request;
            Response = response;
            TimedOut = timedOut;
        }

        /// <summary>Gets the bytes that were written; the reference for this response.</summary>
        public byte[] Request { get; }
        /// <summary>Gets the bytes read back while writing; empty on timeout.</summary>
        public byte[] Response { get; }
        /// <summary>Gets whether the transfer did not finish within the timeout.</summary>
        public bool TimedOut { get; }
    }

    /// <summary>SPI master. Each input request produces exactly one result, in order, carrying the request.</summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("SPI master on digital IO pins. Each request (bytes to write) produces one result with the request, the bytes read back and a timeout flag.")]
    public class DigitalSpi
    {
        /// <summary>Gets or sets the serial number of the device.</summary>
        [Category("Device")]
        [TypeConverter(typeof(SerialNumberConverter))]
        public string? SerialNumber { get; set; }
        /// <summary>Gets or sets the clock pin (DIO index).</summary>
        [Category("Pins")] public int Clock { get; set; }
        /// <summary>Gets or sets the data out pin (DIO index); negative leaves it unused.</summary>
        [Category("Pins")] public int Mosi { get; set; } = 1;
        /// <summary>Gets or sets the data in pin (DIO index); negative leaves it unused.</summary>
        [Category("Pins")] public int Miso { get; set; } = 2;
        /// <summary>Gets or sets the chip select pin (DIO index).</summary>
        [Category("Pins")] public int Select { get; set; } = 3;
        /// <summary>Gets or sets the clock frequency in Hz.</summary>
        [Category("Bus")] public double Frequency { get; set; } = 1e6;
        /// <summary>Gets or sets the SPI mode, 0 to 3.</summary>
        [Category("Bus")] public int Mode { get; set; }
        /// <summary>Gets or sets whether the most significant bit is sent first.</summary>
        [Category("Bus")] public bool MsbFirst { get; set; } = true;
        /// <summary>Gets or sets how long a transfer may take in seconds; 0 disables the timeout.</summary>
        [Category("Bus")]
        [Description("How long a transfer may take in seconds before the result is flagged TimedOut; 0 disables.")]
        public double Timeout { get; set; } = 1;

        /// <summary>Performs a transfer for each request.</summary>
        public IObservable<SpiResult> Process(IObservable<byte[]> source)
        {
            return Observable.Using(() => DeviceManager.Reserve(SerialNumber), reservation =>
            {
                var spi = new SpiMaster(reservation.Device, Clock, Mosi, Miso, Select, Frequency, Mode, MsbFirst);
                var timeout = Timeout;
                return source.Select(request => Observable.FromAsync(async () =>
                {
                    var (timedOut, response) = await ProtocolHelper.RunAsync(() => spi.Transfer(request), timeout).ConfigureAwait(false);
                    return new SpiResult(request, timedOut ? Array.Empty<byte>() : response, timedOut);
                })).Concat();
            });
        }
    }

    /// <summary>A request for <see cref="DigitalI2c"/>.</summary>
    public readonly struct I2cTransfer
    {
        /// <summary>Initializes a new instance of the <see cref="I2cTransfer"/> struct.</summary>
        public I2cTransfer(byte address, byte[] write, int readCount)
        {
            Address = address;
            Write = write;
            ReadCount = readCount;
        }

        /// <summary>Gets the 7-bit device address.</summary>
        public byte Address { get; }
        /// <summary>Gets the bytes to write first; may be empty.</summary>
        public byte[] Write { get; }
        /// <summary>Gets the number of bytes to read afterwards.</summary>
        public int ReadCount { get; }
    }

    /// <summary>The result of a <see cref="DigitalI2c"/> transfer.</summary>
    public readonly struct I2cResult
    {
        /// <summary>Initializes a new instance of the <see cref="I2cResult"/> struct.</summary>
        public I2cResult(I2cTransfer request, byte[] data, bool acknowledged, bool timedOut)
        {
            Request = request;
            Data = data;
            Acknowledged = acknowledged;
            TimedOut = timedOut;
        }

        /// <summary>Gets the request, for reference.</summary>
        public I2cTransfer Request { get; }
        /// <summary>Gets the bytes read.</summary>
        public byte[] Data { get; }
        /// <summary>Gets whether every byte was acknowledged.</summary>
        public bool Acknowledged { get; }
        /// <summary>Gets whether the transfer timed out or the bus failed.</summary>
        public bool TimedOut { get; }
    }

    /// <summary>I2C master. Each input request produces exactly one result, in order, carrying the request.</summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("I2C master on digital IO pins. Each request produces one result with the request, the data read, an acknowledge flag and a timeout flag.")]
    public class DigitalI2c
    {
        /// <summary>Gets or sets the serial number of the device.</summary>
        [Category("Device")]
        [TypeConverter(typeof(SerialNumberConverter))]
        public string? SerialNumber { get; set; }
        /// <summary>Gets or sets the SCL pin (DIO index).</summary>
        [Category("Pins")] public int Scl { get; set; }
        /// <summary>Gets or sets the SDA pin (DIO index).</summary>
        [Category("Pins")] public int Sda { get; set; } = 1;
        /// <summary>Gets or sets the bus rate in Hz.</summary>
        [Category("Bus")] public double Rate { get; set; } = 100e3;
        /// <summary>Gets or sets whether clock stretching is honoured.</summary>
        [Category("Bus")] public bool Stretch { get; set; } = true;
        /// <summary>Gets or sets how long a transfer may take in seconds; 0 disables the timeout.</summary>
        [Category("Bus")]
        [Description("How long a transfer may take in seconds before the result is flagged TimedOut; 0 disables.")]
        public double Timeout { get; set; } = 1;

        /// <summary>Performs a transfer for each request.</summary>
        public IObservable<I2cResult> Process(IObservable<I2cTransfer> source)
        {
            return Observable.Using(() => DeviceManager.Reserve(SerialNumber), reservation =>
            {
                var timeout = Timeout;
                var i2c = new I2cMaster(reservation.Device, Scl, Sda, Rate, timeout, Stretch);
                return source.Select(request => Observable.FromAsync(async () =>
                {
                    var (timedOut, outcome) = await ProtocolHelper.RunAsync(() =>
                    {
                        var data = i2c.Transfer(request.Address, request.Write, request.ReadCount, out var nack);
                        return (data, nack);
                    }, timeout > 0 ? timeout + 0.5 : 0).ConfigureAwait(false);
                    if (timedOut) return new I2cResult(request, Array.Empty<byte>(), false, true);
                    // A negative value is a bus error or device timeout.
                    return new I2cResult(request, outcome.data, outcome.nack == 0, outcome.nack < 0);
                })).Concat();
            });
        }
    }

    /// <summary>UART. Transmits input bytes and emits received bytes as they arrive.</summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("UART on digital IO pins. Input byte arrays are transmitted; received bytes are emitted as they arrive. Any other input type only receives.")]
    public class DigitalUart
    {
        /// <summary>Gets or sets the serial number of the device.</summary>
        [Category("Device")]
        [TypeConverter(typeof(SerialNumberConverter))]
        public string? SerialNumber { get; set; }
        /// <summary>Gets or sets the transmit pin (DIO index); negative leaves it unused.</summary>
        [Category("Pins")] public int Tx { get; set; }
        /// <summary>Gets or sets the receive pin (DIO index); negative leaves it unused.</summary>
        [Category("Pins")] public int Rx { get; set; } = 1;
        /// <summary>Gets or sets the baud rate.</summary>
        [Category("Bus")] public double BaudRate { get; set; } = 9600;
        /// <summary>Gets or sets the number of data bits.</summary>
        [Category("Bus")] public int DataBits { get; set; } = 8;
        /// <summary>Gets or sets the parity: 0 none, 1 odd, 2 even, 3 mark, 4 space.</summary>
        [Category("Bus")] public int Parity { get; set; }
        /// <summary>Gets or sets the number of stop bits.</summary>
        [Category("Bus")] public double StopBits { get; set; } = 1;
        /// <summary>Gets or sets how often received data is polled.</summary>
        [Category("Bus")] public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(10);

        /// <summary>Transmits each array and emits the received bytes.</summary>
        public IObservable<byte[]> Process(IObservable<byte[]> source) => Run(source, transmit: true);

        /// <summary>Emits the received bytes; the input only keeps the operator running.</summary>
        public IObservable<byte[]> Process<TSource>(IObservable<TSource> source) => Run(source, transmit: false);

        IObservable<byte[]> Run<TSource>(IObservable<TSource> source, bool transmit)
        {
            return Observable.Create<byte[]>(observer =>
            {
                var reservation = DeviceManager.Reserve(SerialNumber);
                try
                {
                    var port = new UartPort(reservation.Device, Tx, Rx, BaudRate, DataBits, Parity, StopBits);
                    var polling = Rx < 0 ? Disposable.Empty : Observable.Interval(PollInterval, NewThreadScheduler.Default)
                        .Select(_ => port.Receive()).Where(data => data.Length > 0).Subscribe(observer.OnNext, observer.OnError);
                    var sending = source.Do(value => { if (transmit) port.Send((byte[])(object)value!); })
                        .Subscribe(_ => { }, observer.OnError, observer.OnCompleted);
                    return new CompositeDisposable(polling, sending, reservation);
                }
                catch
                {
                    reservation.Dispose();
                    throw;
                }
            });
        }
    }

    /// <summary>A CAN frame.</summary>
    public readonly struct CanFrame
    {
        /// <summary>Initializes a new instance of the <see cref="CanFrame"/> struct.</summary>
        public CanFrame(int id, byte[] data, bool extended = false, bool remote = false)
        {
            Id = id;
            Data = data;
            Extended = extended;
            Remote = remote;
        }

        /// <summary>Gets the identifier.</summary>
        public int Id { get; }
        /// <summary>Gets the data bytes (up to 8).</summary>
        public byte[] Data { get; }
        /// <summary>Gets whether the identifier is 29 bits.</summary>
        public bool Extended { get; }
        /// <summary>Gets whether this is a remote transmission request.</summary>
        public bool Remote { get; }
    }

    /// <summary>CAN bus. Transmits input frames and emits received frames as they arrive.</summary>
    [Combinator]
    [WorkflowElementCategory(ElementCategory.Combinator)]
    [Description("CAN bus on digital IO pins. Input frames are transmitted; received frames are emitted as they arrive. Any other input type only receives.")]
    public class DigitalCan
    {
        /// <summary>Gets or sets the serial number of the device.</summary>
        [Category("Device")]
        [TypeConverter(typeof(SerialNumberConverter))]
        public string? SerialNumber { get; set; }
        /// <summary>Gets or sets the transmit pin (DIO index); negative leaves it unused.</summary>
        [Category("Pins")] public int Tx { get; set; }
        /// <summary>Gets or sets the receive pin (DIO index); negative leaves it unused.</summary>
        [Category("Pins")] public int Rx { get; set; } = 1;
        /// <summary>Gets or sets the bit rate in Hz.</summary>
        [Category("Bus")] public double BitRate { get; set; } = 1e6;
        /// <summary>Gets or sets whether the bus idles high.</summary>
        [Category("Bus")] public bool PolarityHigh { get; set; }
        /// <summary>Gets or sets how often received frames are polled.</summary>
        [Category("Bus")] public TimeSpan PollInterval { get; set; } = TimeSpan.FromMilliseconds(5);

        /// <summary>Transmits each frame and emits the received frames.</summary>
        public IObservable<CanFrame> Process(IObservable<CanFrame> source) => Run(source, transmit: true);

        /// <summary>Emits the received frames; the input only keeps the operator running.</summary>
        public IObservable<CanFrame> Process<TSource>(IObservable<TSource> source) => Run(source, transmit: false);

        IObservable<CanFrame> Run<TSource>(IObservable<TSource> source, bool transmit)
        {
            return Observable.Create<CanFrame>(observer =>
            {
                var reservation = DeviceManager.Reserve(SerialNumber);
                try
                {
                    var bus = new CanBus(reservation.Device, Tx, Rx, BitRate, PolarityHigh);
                    var polling = Rx < 0 ? Disposable.Empty : Observable.Interval(PollInterval, NewThreadScheduler.Default)
                        .Subscribe(_ =>
                        {
                            while (bus.TryReceive(out var m))
                            {
                                var data = m.Data ?? Array.Empty<byte>();
                                Array.Resize(ref data, Math.Min(Math.Max(m.Dlc, 0), data.Length));
                                observer.OnNext(new CanFrame(m.Id, data, m.Extended, m.Remote));
                            }
                        }, observer.OnError);
                    var sending = source.Do(value =>
                    {
                        if (!transmit) return;
                        var frame = (CanFrame)(object)value!;
                        var data = frame.Data ?? Array.Empty<byte>();
                        var padded = new byte[8];
                        Array.Copy(data, padded, Math.Min(8, data.Length));
                        bus.Send(new CanMessage { Id = frame.Id, Extended = frame.Extended, Remote = frame.Remote, Dlc = Math.Min(8, data.Length), Data = padded });
                    }).Subscribe(_ => { }, observer.OnError, observer.OnCompleted);
                    return new CompositeDisposable(polling, sending, reservation);
                }
                catch
                {
                    reservation.Dispose();
                    throw;
                }
            });
        }
    }
}
