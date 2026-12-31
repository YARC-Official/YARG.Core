using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using YARG.Core.Utility;

namespace YARG.Core.IO.Ini
{
    public enum ModifierType
    {
        None,
        String,
        UInt64,
        Int64,
        UInt32,
        Int32,
        UInt16,
        Int16,
        Bool,
        Float,
        Double,
        Int64Array,
    };

    public readonly struct IniModifierOutline
    {
        public readonly string Output;
        public readonly ModifierType Type;

        public IniModifierOutline(string output, ModifierType type)
        {
            Output = output;
            Type = type;
        }
    };

    public class IniModifierCollection
    {
        private Dictionary<string, string>? _strings; 
        private Dictionary<string, ulong>? _uint64s; 
        private Dictionary<string, long>? _int64s; 
        private Dictionary<string, uint>? _uint32s; 
        private Dictionary<string, int>? _int32s; 
        private Dictionary<string, ushort>? _uint16s; 
        private Dictionary<string, short>? _int16s; 
        private Dictionary<string, bool>? _booleans; 
        private Dictionary<string, float>? _floats; 
        private Dictionary<string, double>? _doubles; 
        private Dictionary<string, (long, long)>? _int64Arrays; 

        public bool Contains(string key)
        {
            static bool DictContains<T>(Dictionary<string, T>? dict, string key)
            {
                return dict != null && dict.ContainsKey(key);
            }

            return DictContains(_strings, key)
                || DictContains(_uint64s, key)
                || DictContains(_int64s, key)
                || DictContains(_uint32s, key)
                || DictContains(_int32s, key)
                || DictContains(_uint16s, key)
                || DictContains(_int16s, key)
                || DictContains(_booleans, key)
                || DictContains(_floats, key)
                || DictContains(_doubles, key)
                || DictContains(_int64Arrays, key);
        }

        public void Add<TChar>(ref YARGTextContainer<TChar> container, in IniModifierOutline outline, bool isChartFile)
            where TChar : unmanaged, IConvertible
        {
            if (IsNumber(outline.Type) && IsBlank(in container, isChartFile))
            {
                Remove(in outline);
                return;
            }

            if (!isChartFile && IsWholeNumber(outline.Type))
            {
                AddWholeNumber(YARGTextReader.ExtractText(ref container, false), in outline);
                return;
            }

            switch (outline.Type)
            {
                case ModifierType.String:
                    _strings ??= new Dictionary<string, string>();
                    _strings[outline.Output] = RichTextUtils.ReplaceColorNames(YARGTextReader.ExtractText(ref container, isChartFile));
                    break;
                case ModifierType.UInt64:
                    {
                        if (!YARGTextReader.TryExtract(ref container, out ulong value))
                        {
                            value = 0;
                        }
                        _uint64s ??= new Dictionary<string, ulong>();
                        _uint64s[outline.Output] = value;
                        break;
                    }
                case ModifierType.Int64:
                    {
                        if (!YARGTextReader.TryExtract(ref container, out long value))
                        {
                            value = 0;
                        }
                        _int64s ??= new Dictionary<string, long>();
                        _int64s[outline.Output] = value;
                        break;
                    }
                case ModifierType.UInt32:
                    {
                        if (!YARGTextReader.TryExtract(ref container, out uint value))
                        {
                            value = 0;
                        }
                        _uint32s ??= new Dictionary<string, uint>();
                        _uint32s[outline.Output] = value;
                        break;
                    }
                case ModifierType.Int32:
                    {
                        if (!YARGTextReader.TryExtract(ref container, out int value))
                        {
                            value = 0;
                        }
                        _int32s ??= new Dictionary<string, int>();
                        _int32s[outline.Output] = value;
                        break;
                    }
                case ModifierType.UInt16:
                    {
                        if (!YARGTextReader.TryExtract(ref container, out ushort value))
                        {
                            value = 0;
                        }
                        _uint16s ??= new Dictionary<string, ushort>();
                        _uint16s[outline.Output] = value;
                        break;
                    }
                case ModifierType.Int16:
                    {
                        if (!YARGTextReader.TryExtract(ref container, out short value))
                        {
                            value = 0;
                        }
                        _int16s ??= new Dictionary<string, short>();
                        _int16s[outline.Output] = value;
                        break;
                    }
                case ModifierType.Bool:
                    _booleans ??= new Dictionary<string, bool>();
                    _booleans[outline.Output] = YARGTextReader.ExtractBoolean(in container);
                    break;
                case ModifierType.Float:
                    {
                        if (!YARGTextReader.TryExtract(ref container, out float value))
                        {
                            value = 0;
                        }
                        _floats ??= new Dictionary<string, float>();
                        _floats[outline.Output] = value;
                        break;
                    }
                case ModifierType.Double:
                    {
                        if (!YARGTextReader.TryExtract(ref container, out double value))
                        {
                            value = 0;
                        }
                        _doubles ??= new Dictionary<string, double>();
                        _doubles[outline.Output] = value;
                        break;
                    }
                case ModifierType.Int64Array:
                    long i641, i642;
                    if (YARGTextReader.TryExtract(ref container, out i641))
                    {
                        YARGTextReader.SkipWhitespaceAndEquals(ref container);
                        if (!YARGTextReader.TryExtract(ref container, out i642))
                        {
                            i642 = -1;
                        }
                    }
                    else
                    {
                        i641 = -1;
                        i642 = -1;
                    }
                    _int64Arrays ??= new Dictionary<string, (long, long)>();
                    _int64Arrays[outline.Output] = (i641, i642);
                    break;
            }
        }

        public void AddSng(ref YARGTextContainer<byte> container, int length, in IniModifierOutline outline)
        {
            // An SNG value carries its length, so a blank one is only white space
            if (IsNumber(outline.Type) && IsBlank(in container, length))
            {
                Remove(in outline);
                return;
            }

            if (IsWholeNumber(outline.Type))
            {
                unsafe
                {
                    AddWholeNumber(Encoding.UTF8.GetString(container.PositionPointer, length).Trim(), in outline);
                }
                return;
            }

            switch (outline.Type)
            {
                case ModifierType.String:
                    unsafe
                    {
                        _strings ??= new Dictionary<string, string>();
                        _strings[outline.Output] = RichTextUtils.ReplaceColorNames(Encoding.UTF8.GetString(container.PositionPointer, length));
                    }
                    break;
                case ModifierType.Bool:
                    _booleans ??= new Dictionary<string, bool>();
                    _booleans[outline.Output] = YARGTextReader.ExtractBoolean(in container);
                    break;
                case ModifierType.Float:
                    {
                        if (!YARGTextReader.TryExtract(ref container, out float value))
                        {
                            value = 0;
                        }
                        _floats ??= new Dictionary<string, float>();
                        _floats[outline.Output] = value;
                        break;
                    }
                case ModifierType.Double:
                    {
                        if (!YARGTextReader.TryExtract(ref container, out double value))
                        {
                            value = 0;
                        }
                        _doubles ??= new Dictionary<string, double>();
                        _doubles[outline.Output] = value;
                        break;
                    }
                case ModifierType.Int64Array:
                    long i641, i642;
                    if (!YARGTextReader.TryExtractWithWhitespace(ref container, out i641))
                    {
                        i641 = -1;
                        i642 = -1;
                    }
                    else if (!YARGTextReader.TryExtract(ref container, out i642))
                    {
                        i642 = -1;
                    }
                    _int64Arrays ??= new Dictionary<string, (long, long)>();
                    _int64Arrays[outline.Output] = (i641, i642);
                    break;
            }
        }

        /// <summary>
        /// Whether a blank value (nothing, or only white space) of this type is read as not set, as if the key were
        /// missing, as the spec says. Otherwise it would read as 0, or -1 for an array, which a key can also be set to.
        /// Blank text is still empty, and a blank boolean still false.
        /// </summary>
        private static bool IsNumber(ModifierType type)
        {
            return type is not (ModifierType.None or ModifierType.String or ModifierType.Bool);
        }

        private static bool IsWholeNumber(ModifierType type)
        {
            return type is ModifierType.UInt64 or ModifierType.Int64 or ModifierType.UInt32
                or ModifierType.Int32 or ModifierType.UInt16 or ModifierType.Int16;
        }

        /// <summary>
        /// Reads a whole number of song.ini or .sng metadata as Clone Hero does, as the spec says: the value, without
        /// the white space around it, is an optional sign and digits within the 32-bit range, in every key. Anything
        /// else, such as 1.5, 12abc or 01:20, is not set, as if the key weren't there, as a blank value is.
        /// A number the key's type can't hold reads as the type's parser reads it: a negative number in an unsigned
        /// key as 0, and one beyond a 16-bit key's range as the nearest limit.
        /// </summary>
        private void AddWholeNumber(string value, in IniModifierOutline outline)
        {
            if (!int.TryParse(value, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out int number))
            {
                Remove(in outline);
                return;
            }

            switch (outline.Type)
            {
                case ModifierType.UInt64:
                    _uint64s ??= new Dictionary<string, ulong>();
                    _uint64s[outline.Output] = (ulong) Math.Max(number, 0);
                    break;
                case ModifierType.Int64:
                    _int64s ??= new Dictionary<string, long>();
                    _int64s[outline.Output] = number;
                    break;
                case ModifierType.UInt32:
                    _uint32s ??= new Dictionary<string, uint>();
                    _uint32s[outline.Output] = (uint) Math.Max(number, 0);
                    break;
                case ModifierType.Int32:
                    _int32s ??= new Dictionary<string, int>();
                    _int32s[outline.Output] = number;
                    break;
                case ModifierType.UInt16:
                    _uint16s ??= new Dictionary<string, ushort>();
                    _uint16s[outline.Output] = (ushort) Math.Clamp(number, 0, ushort.MaxValue);
                    break;
                case ModifierType.Int16:
                    _int16s ??= new Dictionary<string, short>();
                    _int16s[outline.Output] = (short) Math.Clamp(number, short.MinValue, short.MaxValue);
                    break;
            }
        }

        /// <summary>
        /// Removes the value of the key's earlier lines: the last line of a key counts, and a blank or unreadable one sets nothing.
        /// A line of another name for the key counts as a line of it, such as track and album_track.
        /// </summary>
        private void Remove(in IniModifierOutline outline)
        {
            switch (outline.Type)
            {
                case ModifierType.UInt64:     _uint64s?.Remove(outline.Output);     break;
                case ModifierType.Int64:      _int64s?.Remove(outline.Output);      break;
                case ModifierType.UInt32:     _uint32s?.Remove(outline.Output);     break;
                case ModifierType.Int32:      _int32s?.Remove(outline.Output);      break;
                case ModifierType.UInt16:     _uint16s?.Remove(outline.Output);     break;
                case ModifierType.Int16:      _int16s?.Remove(outline.Output);      break;
                case ModifierType.Float:      _floats?.Remove(outline.Output);      break;
                case ModifierType.Double:     _doubles?.Remove(outline.Output);     break;
                case ModifierType.Int64Array: _int64Arrays?.Remove(outline.Output); break;
            }
        }

        private static bool IsBlank<TChar>(in YARGTextContainer<TChar> container, bool isChartFile)
            where TChar : unmanaged, IConvertible
        {
            // After the key's `=`, a blank value leaves the container at the end of the line
            if (container.IsAtEnd() || container.Get() == '\n')
            {
                return true;
            }

            // White space outside of ASCII, such as a no-break space, is blank too, as `ExtractText` trims it
            if (container.Get() < 0x80)
            {
                return false;
            }
            var value = container;
            return YARGTextReader.ExtractText(ref value, isChartFile).Length == 0;
        }

        private static unsafe bool IsBlank(in YARGTextContainer<byte> container, int length)
        {
            bool isAscii = true;
            for (int i = 0; i < length; ++i)
            {
                byte b = container.PositionPointer[i];
                if (b >= 0x80)
                {
                    isAscii = false;
                }
                else if (b > YARGTextReader.WHITESPACE_LIMIT)
                {
                    return false;
                }
            }
            // White space outside of ASCII, such as a no-break space, is blank too, as `AddWholeNumber` trims it
            return isAscii || string.IsNullOrWhiteSpace(Encoding.UTF8.GetString(container.PositionPointer, length));
        }

        public void Union(IniModifierCollection source)
        {
            if (source._strings != null)
            {
                _strings ??= new Dictionary<string, string>();
                foreach (var node in source._strings)
                {
                    if (!_strings.TryGetValue(node.Key, out string str) || string.IsNullOrEmpty(str))
                    {
                        _strings[node.Key] = node.Value;
                    }
                }
            }

            Union(ref _uint64s, source._uint64s);
            Union(ref _int64s, source._int64s);
            Union(ref _uint32s, source._uint32s);
            Union(ref _int32s, source._int32s);
            Union(ref _uint16s, source._uint16s);
            Union(ref _int16s, source._int16s);
            Union(ref _booleans, source._booleans);
            Union(ref _floats, source._floats);
            Union(ref _doubles, source._doubles);
            Union(ref _int64Arrays, source._int64Arrays);
        }

        public bool IsEmpty()
        {
            static bool DictEmpty<T>(Dictionary<string, T>? dict)
            {
                return dict == null || dict.Count == 0;
            }

            return DictEmpty(_strings)
                && DictEmpty(_uint64s)
                && DictEmpty(_int64s)
                && DictEmpty(_uint32s)
                && DictEmpty(_int32s)
                && DictEmpty(_uint16s)
                && DictEmpty(_int16s)
                && DictEmpty(_booleans)
                && DictEmpty(_floats)
                && DictEmpty(_doubles)
                && DictEmpty(_int64Arrays);
        }

        public bool Extract(string key, out string value)
        {
#if DEBUG
            ThrowIfMismatch(key, ModifierType.String, "Mismatched modifier types - String requested");
#endif
            value = default!;
            return _strings != null && _strings.Remove(key, out value);
        }

        public bool Extract(string key, out ulong value)
        {
#if DEBUG
            ThrowIfMismatch(key, ModifierType.UInt64, "Mismatched modifier types - UInt64 requested");
#endif
            value = default!;
            return _uint64s != null && _uint64s.Remove(key, out value);
        }

        public bool Extract(string key, out long value)
        {
#if DEBUG
            ThrowIfMismatch(key, ModifierType.Int64, "Mismatched modifier types - Int64 requested");
#endif
            value = default!;
            return _int64s != null && _int64s.Remove(key, out value);
        }

        public bool Extract(string key, out uint value)
        {
#if DEBUG
            ThrowIfMismatch(key, ModifierType.UInt32, "Mismatched modifier types - UInt32 requested");
#endif
            value = default!;
            return _uint32s != null && _uint32s.Remove(key, out value);
        }

        public bool Extract(string key, out int value)
        {
#if DEBUG
            ThrowIfMismatch(key, ModifierType.Int32, "Mismatched modifier types - Int32 requested");
#endif
            value = default!;
            return _int32s != null && _int32s.Remove(key, out value);
        }

        public bool Extract(string key, out ushort value)
        {
#if DEBUG
            ThrowIfMismatch(key, ModifierType.UInt16, "Mismatched modifier types - UInt16 requested");
#endif
            value = default!;
            return _uint16s != null && _uint16s.Remove(key, out value);
        }

        public bool Extract(string key, out short value)
        {
#if DEBUG
            ThrowIfMismatch(key, ModifierType.Int16, "Mismatched modifier types - Int16 requested");
#endif
            value = default!;
            return _int16s != null && _int16s.Remove(key, out value);
        }

        public bool Extract(string key, out bool value)
        {
#if DEBUG
            ThrowIfMismatch(key, ModifierType.Bool, "Mismatched modifier types - Boolean requested");
#endif
            value = default!;
            return _booleans != null && _booleans.Remove(key, out value);
        }

        public bool Extract(string key, out float value)
        {
#if DEBUG
            ThrowIfMismatch(key, ModifierType.Float, "Mismatched modifier types - Float requested");
#endif
            value = default!;
            return _floats != null && _floats.Remove(key, out value);
        }

        public bool Extract(string key, out double value)
        {
#if DEBUG
            ThrowIfMismatch(key, ModifierType.Double, "Mismatched modifier types - Double requested");
#endif
            value = default!;
            return _doubles != null && _doubles.Remove(key, out value);
        }

        public bool Extract(string key, out (long, long) values)
        {
#if DEBUG
            ThrowIfMismatch(key, ModifierType.Int64Array, "Mismatched modifier types - Int64Array requested");
#endif
            values = default!;
            return _int64Arrays != null && _int64Arrays.Remove(key, out values);
        }

        private static void Union<TValue>(ref Dictionary<string, TValue>? dest, Dictionary<string, TValue>? source)
            where TValue : unmanaged, IEquatable<TValue>
        {
            if (source != null)
            {
                dest ??= new Dictionary<string, TValue>();
                foreach (var node in source)
                {
                    if (!dest.TryGetValue(node.Key, out var value) || value.Equals(default))
                    {
                        dest[node.Key] = node.Value;
                    }
                }
            }
        }

#if DEBUG
        private static Dictionary<string, ModifierType> _debugValidation = new();
        private static void ThrowIfMismatch(string key, ModifierType type, string error)
        {
            lock (_debugValidation)
            {
                if (_debugValidation.TryGetValue(key, out var value) && value != type)
                {
                    throw new InvalidOperationException(error);
                }
                _debugValidation[key] = type;
            }
        }
#endif
    }
}
