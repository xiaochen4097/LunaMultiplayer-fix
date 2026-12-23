using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Timers;

namespace LmpMasterServer.Structure
{
    public class TimeoutConcurrentDictionary<TKey, TValue>
    {
        private readonly double _timeutInMs;
        private readonly ConcurrentDictionary<TKey, TimedValue> _dictionary = new ConcurrentDictionary<TKey, TimedValue>();

        private class TimedValue
        {
            private readonly Timer _timer;
            public readonly TValue Value;
            private readonly TKey _key;
            private readonly ConcurrentDictionary<TKey, TimedValue> _dictionary;

            public TimedValue(TKey key, TValue value, double timeout, ConcurrentDictionary<TKey, TimedValue> dictionary)
            {
                _key = key;
                Value = value;
                _dictionary = dictionary;
                _timer = new Timer(timeout);
                _timer.AutoReset = false;
                _timer.Elapsed += Elapsed_Event;
            }

            public void Start()
            {
                _timer.Start();
            }

            public void Dispose()
            {
                _timer.Elapsed -= Elapsed_Event;
                _timer.Dispose();
            }

            private void Elapsed_Event(object sender, ElapsedEventArgs e)
            {
                _timer.Elapsed -= Elapsed_Event;
                _timer.Dispose();
                ((ICollection<KeyValuePair<TKey, TimedValue>>)_dictionary).Remove(new KeyValuePair<TKey, TimedValue>(_key, this));
            }
        }

        public TimeoutConcurrentDictionary(double timeoutInMs) => _timeutInMs = timeoutInMs;

        public bool TryAdd(TKey key, TValue value)
        {
            var timedValue = new TimedValue(key, value, _timeutInMs, _dictionary);
            if (_dictionary.TryAdd(key, timedValue))
            {
                timedValue.Start();
                return true;
            }

            timedValue.Dispose();
            return false;
        }

        public bool TryGet(TKey key, out TValue value)
        {
            if (_dictionary.TryGetValue(key, out var timedVal))
            {
                value = timedVal.Value;
                return true;
            }

            value = default(TValue);
            return false;
        }
    }
}
