// -----------------------------------------------------------------------------------------
// TuneKit: LiveData - Runtime ScriptableObject Editor
// Copyright (c) 2026 PaleFernStudio. All rights reserved.
//
// This code is part of the TuneKit: LiveData package.
// Usage is governed by the Unity Asset Store EULA.
// -----------------------------------------------------------------------------------------

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using LiveData.Core.Model;
using LiveData.Core.Reflection;
using UnityEngine;
using T = LiveData.Core.LiveDataTheme;

namespace LiveData.Core
{
    /// <summary>What a board needs from the window it is drawn in: the overlay or the editor window.</summary>
    internal interface IBoardHost
    {
        Texture2D Icon(string name);
        float RowHeight { get; }
        /// <summary>Re-read what is on screen now and then, because the running game may change it.</summary>
        bool IsLive { get; }
        string DisplayName(ScriptableObject so);
        /// <summary><paramref name="anchor"/> is in the coordinates the board was drawn in.</summary>
        void OpenMenu(Rect anchor, List<OverlayMenuItem> items);
        void ShowProCard(string title, string body);
        void RecordUndo(ScriptableObject[] assets, string label);
        /// <summary>After a write. <paramref name="path"/> is null when several fields changed at once.</summary>
        void AfterEdit(ScriptableObject so, string path, object value);
        void Open(ScriptableObject so);
        /// <summary>The overlay can pin a cell to its Watch view; the editor window cannot.</summary>
        bool CanWatch { get; }
        void Watch(ScriptableObject so, string path, string label);
    }

    /// <summary>One column of a board: a field every asset of the type has, or (Pro) a formula.</summary>
    public sealed class BoardColumn
    {
        /// <summary>Serialized path of the field, e.g. <c>stats.damage</c>. Null for a formula column.</summary>
        public string Path { get; internal set; }
        public string Label { get; internal set; }
        public Type Type { get; internal set; }
        public bool IsNumeric { get; internal set; }
        public bool IsInteger { get; internal set; }
        public bool IsEditable { get; internal set; }
        public string Unit { get; internal set; }
        public float Step { get; internal set; }
        /// <summary>The formula text of a formula column; null for a field.</summary>
        public string Formula { get; internal set; }
        public bool IsFormula { get { return Formula != null; } }

        internal object Compiled;     // formula, compiled (Pro)
        internal string Error;        // why a formula cannot be evaluated
        internal string Header;       // label + unit, as drawn
        internal float Width;
        internal bool Hidden;
        internal string Key;          // normalised name for filters and formulas
    }

    /// <summary>
    /// The Balance Board: every asset of one type as a table - sort, filter and edit cells, with the
    /// same change tracking, history and saving as the rest of the tool. Drawn by the overlay and by
    /// the editor window alike.
    /// </summary>
    /// <remarks>
    /// Cell text is cached per row and refreshed only when a row changes (or, while the game runs,
    /// for the rows on screen twice a second), and only the visible rows and columns are drawn, so a
    /// board of a thousand assets costs about as much as one of ten.
    ///
    /// Row order is kept stable after an edit - a row does not jump away under the pointer because
    /// its new value sorts elsewhere. Clicking the column header again re-sorts.
    ///
    /// Bulk Edit, Formula Columns, Outlier Check and pasting blocks are Pro, in LiveDataBoard.Pro.cs,
    /// reached only through partial methods; Lite shows them as locked buttons.
    /// </remarks>
    public sealed partial class LiveDataBoard
    {
        private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        private const string PrefPrefix = "TuneKitLiveData.v2.";
        private const float ToolbarH = 38f, BarH = 34f, HeaderH = 26f;
        private const string EditControl = "LDBoardEdit", FilterControl = "LDBoardFilter";

        private readonly ChangeTracker _tracker;
        internal IBoardHost Host;

        private readonly List<ScriptableObject> _assets = new List<ScriptableObject>();
        private readonly Dictionary<ScriptableObject, int> _rowOf = new Dictionary<ScriptableObject, int>();
        private readonly List<BoardColumn> _columns = new List<BoardColumn>();
        private string[][] _text = new string[0][];
        private double[][] _num = new double[0][];
        private bool[] _stale = new bool[0];
        private bool _anyStale;

        // Outlier Check (Pro) fills these; the shared drawing only reads them.
        private bool _outliersOn;
        private bool _outliersDirty = true;
        private bool[][] _outlier;
        private int _outlierCount;

        private readonly List<int> _order = new List<int>();   // asset rows shown, in display order
        private bool _orderDirty = true;
        private string _filter = "";
        private string _filterError;
        private readonly List<Condition> _conditions = new List<Condition>();
        private int _sortCol = -1;                               // -1 none, -2 the name column
        private bool _sortAsc = true;

        public LiveDataBoard(ChangeTracker tracker)
        {
            _tracker = tracker ?? new ChangeTracker();
        }

        // -----------------------------------------------------------------------------------------
        // Model
        // -----------------------------------------------------------------------------------------

        public Type Type { get; private set; }
        public IList<BoardColumn> Columns { get { return _columns.AsReadOnly(); } }
        public int AssetCount { get { return _assets.Count; } }

        /// <summary>Rows that pass the filter.</summary>
        public int RowCount { get { EnsureOrder(); return _order.Count; } }

        /// <summary>Shows <paramref name="assets"/>, all of <paramref name="type"/>.</summary>
        public void Load(Type type, IList<ScriptableObject> assets)
        {
            bool sameType = type == Type;
            Type = type;
            _assets.Clear();
            _rowOf.Clear();
            if (assets != null)
            {
                foreach (var so in assets)
                {
                    if (so == null || _rowOf.ContainsKey(so)) continue;
                    _rowOf[so] = _assets.Count;
                    _assets.Add(so);
                }
            }

            if (!sameType)
            {
                _sortCol = -1;
                _filter = "";
                _scroll = Vector2.zero;
                _widthsReady = false;
            }
            ClearSelection();
            CancelEdit();
            BuildColumns();
            AllocateCache();
            _orderDirty = true;
            _outliersDirty = true;
        }

        /// <summary>Re-reads every value, e.g. after an undo.</summary>
        public void RefreshAll()
        {
            for (int i = 0; i < _stale.Length; i++) _stale[i] = true;
            _anyStale = true;
        }

        /// <summary>Re-reads one asset's values the next time they are needed.</summary>
        public void MarkStale(ScriptableObject so)
        {
            int row;
            if (so != null && _rowOf.TryGetValue(so, out row)) { _stale[row] = true; _anyStale = true; }
        }

        public ScriptableObject RowAsset(int displayRow)
        {
            EnsureOrder();
            return displayRow >= 0 && displayRow < _order.Count ? _assets[_order[displayRow]] : null;
        }

        public string Text(int displayRow, int column)
        {
            EnsureOrder();
            return _text[_order[displayRow]][column];
        }

        /// <summary>The cell as a number, or NaN when it is not one.</summary>
        public double Number(int displayRow, int column)
        {
            EnsureOrder();
            return _num[_order[displayRow]][column];
        }

        public int ColumnIndex(string pathOrLabel)
        {
            string key = Normalise(pathOrLabel);
            for (int i = 0; i < _columns.Count; i++)
            {
                var c = _columns[i];
                if (string.Equals(c.Path, pathOrLabel, StringComparison.OrdinalIgnoreCase) || c.Key == key) return i;
            }
            return -1;
        }

        /// <summary>
        /// Names or values to look for, or conditions such as <c>damage &gt; 20</c>; several are
        /// combined with <c>;</c> or <c>and</c>.
        /// </summary>
        public string Filter
        {
            get { return _filter; }
            set
            {
                value = value ?? "";
                if (value == _filter) return;
                _filter = value;
                ParseFilter();
                _orderDirty = true;
            }
        }

        /// <summary>Why the filter could not be read, or null.</summary>
        public string FilterError { get { return _filterError; } }

        public void SortBy(int column, bool ascending)
        {
            _sortCol = column;
            _sortAsc = ascending;
            _orderDirty = true;
        }

        public int SortColumn { get { return _sortCol; } }
        public bool SortAscending { get { return _sortAsc; } }

        /// <summary>
        /// Sets a cell from what a person typed: a value, or for numbers an expression such as
        /// <c>+10%</c> or <c>*1.5</c> applied to the current value.
        /// </summary>
        public bool TrySetCell(int displayRow, int column, string text, out string error)
        {
            error = null;
            EnsureOrder();
            if (displayRow < 0 || displayRow >= _order.Count || column < 0 || column >= _columns.Count)
            {
                error = "There is no such cell.";
                return false;
            }
            return TrySetRow(_order[displayRow], column, text, out error);
        }

        private bool TrySetRow(int row, int column, string text, out string error)
        {
            var c = _columns[column];
            if (!c.IsEditable)
            {
                error = c.IsFormula ? c.Label + " is calculated." : c.Label + " can't be edited in the table - open the asset to change it.";
                return false;
            }
            object current;
            Type type;
            if (!ValueWalker.TryGet(_assets[row], c.Path, out current, out type))
            {
                error = "That value can't be read.";
                return false;
            }
            object value;
            if (!ParseCell(c, text, current, out value, out error)) return false;
            Write(row, c, current, value, "Edit " + c.Label);
            return true;
        }

        /// <summary>
        /// Turns typed text into a value for <paramref name="c"/>. Numbers accept expressions relative
        /// to <paramref name="current"/>, and a typed decimal comma.
        /// </summary>
        internal static bool ParseCell(BoardColumn c, string text, object current, out object value, out string error)
        {
            value = null;
            error = null;
            string raw = text ?? "";
            text = raw.Trim();
            Type t = c.Type;

            if (c.IsNumeric)
            {
                double d;
                if (NumberExpression.IsExpression(text))
                {
                    if (!NumberExpression.TryEvaluate(text, ToNumber(current), out d))
                    {
                        error = "Couldn't work out \"" + text + "\".";
                        return false;
                    }
                }
                else if (!TryParseNumber(text, out d))
                {
                    error = "\"" + text + "\" isn't a number.";
                    return false;
                }
                return TryToNumericType(c, d, out value, out error);
            }

            if (t == typeof(bool))
            {
                string s = text.ToLowerInvariant();
                if (s == "true" || s == "1" || s == "yes" || s == "y" || s == "x" || s == "on") { value = true; return true; }
                if (s == "false" || s == "0" || s == "no" || s == "n" || s == "" || s == "off") { value = false; return true; }
                error = "\"" + text + "\" isn't true or false.";
                return false;
            }

            if (t.IsEnum)
            {
                foreach (string name in Enum.GetNames(t))
                {
                    if (string.Equals(name, text, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(ReflectionEngine.NicifyVariableName(name), text, StringComparison.OrdinalIgnoreCase))
                    {
                        value = Enum.Parse(t, name);
                        return true;
                    }
                }
                long n;
                if (long.TryParse(text, NumberStyles.Integer, Inv, out n))
                {
                    value = Enum.ToObject(t, n);
                    return true;
                }
                error = "\"" + text + "\" isn't one of: " + string.Join(", ", Enum.GetNames(t)) + ".";
                return false;
            }

            if (t == typeof(string))
            {
                value = raw;
                return true;
            }

            // Vectors: "1; 2; 3", "1, 2, 3" or "(1, 2, 3)".
            string v = text.Trim('(', ')', '[', ']', ' ');
            if (v.IndexOf(';') < 0) v = v.Replace(',', ';');
            v = v.Replace(" ", "");
            if (ValueCodec.TryParse(v, t, out value)) return true;
            error = "\"" + text + "\" isn't a " + t.Name + ".";
            return false;
        }

        internal static bool TryToNumericType(BoardColumn c, double d, out object value, out string error)
        {
            value = null;
            error = null;
            if (double.IsNaN(d) || double.IsInfinity(d))
            {
                error = "That isn't a finite number.";
                return false;
            }
            if (c.Step > 0f) d = Math.Round(d / c.Step) * c.Step;
            if (c.IsInteger) d = Math.Round(d, MidpointRounding.AwayFromZero);
            try
            {
                value = Convert.ChangeType(d, c.Type, Inv);
                return true;
            }
            catch (OverflowException)
            {
                error = "Too large for " + c.Type.Name + ".";
                return false;
            }
        }

        internal static bool TryParseNumber(string text, out double d)
        {
            if (double.TryParse(text, NumberStyles.Float, Inv, out d)) return true;
            // A decimal comma, as typed on many keyboards.
            return text.IndexOf('.') < 0 && text.IndexOf(',') >= 0 &&
                   double.TryParse(text.Replace(',', '.'), NumberStyles.Float, Inv, out d);
        }

        private void Write(int row, BoardColumn c, object current, object value, string label)
        {
            var so = _assets[row];
            string before = ValueCodec.Format(current), after = ValueCodec.Format(value);
            if (before == after) return;

            if (Host != null) Host.RecordUndo(new[] { so }, label);
            _tracker.EnsureBaseline(so);
            if (!ReflectionEngine.TrySetByPath(so, c.Path, ValueCodec.Copy(value))) return;
            _tracker.RecordField(so, c.Path, c.Label, before, after);
            Touched(so, c.Path, value);
        }

        private void Touched(ScriptableObject so, string path, object value)
        {
#if UNITY_EDITOR
            UnityEditor.EditorUtility.SetDirty(so);
#endif
            _tracker.Refresh(so);
            int row;
            if (_rowOf.TryGetValue(so, out row)) ReadRow(row);
            if (Host != null) Host.AfterEdit(so, path, value);
        }

        /// <summary>True if the cell differs from what was last saved.</summary>
        public bool IsChanged(int displayRow, int column)
        {
            EnsureOrder();
            var c = _columns[column];
            return c.Path != null && _tracker.IsChanged(_assets[_order[displayRow]], c.Path);
        }

        // -----------------------------------------------------------------------------------------
        // Columns and values
        // -----------------------------------------------------------------------------------------

        partial void AddFormulaColumns(List<BoardColumn> columns);
        partial void EvaluateFormulas(int row);
        partial void ComputeOutliers();

        private readonly Dictionary<string, float> _keptWidths = new Dictionary<string, float>();

        private void BuildColumns()
        {
            // Columns are rebuilt on a reload of the same type or a new formula: keep the widths of the
            // ones that survive (including widths set by hand), and measure the rest on the next draw.
            _keptWidths.Clear();
            foreach (var c in _columns) if (c.Width > 0f) _keptWidths[c.Path ?? "=" + c.Label] = c.Width;
            _columns.Clear();
            if (_assets.Count > 0)
            {
                AddColumns(ReflectionEngine.GetInspectableFields(_assets[0]), null, 0);
                AddFormulaColumns(_columns);
            }
            LoadHidden();
            foreach (var c in _columns)
            {
                float w;
                if (_keptWidths.TryGetValue(c.Path ?? "=" + c.Label, out w)) c.Width = w;
            }
            _widthsReady = false;
        }

        private void AddColumns(List<FieldData> fields, string prefix, int depth)
        {
            if (fields == null) return;
            foreach (var f in fields)
            {
                if (f.IsList || f.IsArray || f.IsManagedReference) continue;   // one value per cell only
                if (f.IsNestedObject)
                {
                    if (depth < 3) AddColumns(f.Children, prefix == null ? f.Name : prefix + " · " + f.Name, depth + 1);
                    continue;
                }
                Type t = f.FieldType;
                if (!ValueCodec.IsLeaf(t)) continue;

                bool numeric = IsNumericType(t);
                var c = new BoardColumn
                {
                    Path = f.Path,
                    Label = prefix == null ? f.Name : prefix + " · " + f.Name,
                    Type = t,
                    IsNumeric = numeric,
                    IsInteger = numeric && t != typeof(float) && t != typeof(double) && t != typeof(decimal),
                    IsEditable = !f.IsReadOnly && (numeric || t == typeof(bool) || t.IsEnum || t == typeof(string) ||
                                  t == typeof(Vector2) || t == typeof(Vector3) || t == typeof(Vector4) ||
                                  t == typeof(Vector2Int) || t == typeof(Vector3Int)),
                    Unit = f.Unit,
                    Step = f.Step
                };
                Finish(c);
                _columns.Add(c);
            }
        }

        internal static void Finish(BoardColumn c)
        {
            c.Header = string.IsNullOrEmpty(c.Unit) ? c.Label : c.Label + " (" + c.Unit + ")";
            c.Key = Normalise(c.Label);
        }

        internal static bool IsNumericType(Type t)
        {
            return (t.IsPrimitive && t != typeof(bool) && t != typeof(char) && t != typeof(IntPtr) && t != typeof(UIntPtr))
                   || t == typeof(decimal);
        }

        internal static string Normalise(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder(s.Length);
            foreach (char ch in s)
            {
                if (char.IsLetterOrDigit(ch)) sb.Append(char.ToLowerInvariant(ch));
            }
            return sb.ToString();
        }

        private void AllocateCache()
        {
            int rows = _assets.Count, cols = _columns.Count;
            _text = new string[rows][];
            _num = new double[rows][];
            _stale = new bool[rows];
            for (int i = 0; i < rows; i++)
            {
                _text[i] = new string[cols];
                _num[i] = new double[cols];
                ReadRow(i);
            }
            _anyStale = false;
            _outlier = null;
        }

        private void ReadRow(int row)
        {
            var so = _assets[row];
            string[] text = _text[row];
            double[] num = _num[row];
            for (int c = 0; c < _columns.Count; c++)
            {
                var col = _columns[c];
                if (col.IsFormula) continue;
                object v;
                Type t;
                if (so != null && ValueWalker.TryGet(so, col.Path, out v, out t))
                {
                    text[c] = Display(v);
                    num[c] = ToNumber(v);
                }
                else
                {
                    text[c] = "";
                    num[c] = double.NaN;
                }
            }
            EvaluateFormulas(row);
            _stale[row] = false;
            _outliersDirty = true;
        }

        private void EnsureFresh()
        {
            if (!_anyStale) return;
            for (int i = 0; i < _stale.Length; i++)
            {
                if (_stale[i]) ReadRow(i);
            }
            _anyStale = false;
        }

        internal static double ToNumber(object v)
        {
            if (v == null) return double.NaN;
            if (v is bool) return (bool)v ? 1 : 0;
            if (v is Enum) return Convert.ToDouble(Convert.ToInt64(v, Inv), Inv);
            if (v is IConvertible && IsNumericType(v.GetType())) return Convert.ToDouble(v, Inv);
            return double.NaN;
        }

        /// <summary>How a value reads in a cell.</summary>
        internal static string Display(object v)
        {
            if (v == null) return "None";
            var uo = v as UnityEngine.Object;
            if (v is UnityEngine.Object) return uo != null ? uo.name : "None";
            if (v is float) return Compact((float)v);
            if (v is double) return Compact((double)v);
            if (v is bool) return (bool)v ? "true" : "false";
            var s = v as string;
            if (s != null)
            {
                int nl = s.IndexOf('\n');
                if (nl >= 0) s = s.Substring(0, nl) + " …";
                return s.Length > 200 ? s.Substring(0, 200) : s;
            }
            if (v is Enum) return v.ToString();
            if (v is Color)
            {
                var c = (Color)v;
                return "#" + ColorUtility.ToHtmlStringRGB(c) + (c.a < 1f ? " " + Mathf.RoundToInt(c.a * 100) + "%" : "");
            }
            var curve = v as AnimationCurve;
            if (curve != null) return "Curve · " + curve.length + " keys";
            if (v is LayerMask) return ((LayerMask)v).value.ToString(Inv);
            if (v is IFormattable && IsNumericType(v.GetType())) return ((IFormattable)v).ToString(null, Inv);
            return ValueCodec.Format(v).Replace(";", "; ");
        }

        internal static string Compact(double d)
        {
            if (double.IsNaN(d) || double.IsInfinity(d)) return "—";
            if (Math.Abs(d) < 1e15 && d == Math.Floor(d)) return ((long)d).ToString(Inv);
            return d.ToString("0.####", Inv);
        }

        // -----------------------------------------------------------------------------------------
        // Filter and sort
        // -----------------------------------------------------------------------------------------

        private sealed class Condition
        {
            public int Column = -1;    // -1: text anywhere in the row
            public string Op;
            public double Value;
            public string Text;
        }

        private static readonly Regex ConditionPattern =
            new Regex(@"^\s*(.+?)\s*(<=|>=|!=|==|=|<|>)\s*(-?[0-9]+(?:[.,][0-9]+)?)\s*$", RegexOptions.CultureInvariant);
        private static readonly Regex ConditionSplit = new Regex(@"\s*;\s*|\s+and\s+", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        private void ParseFilter()
        {
            _conditions.Clear();
            _filterError = null;
            if (string.IsNullOrEmpty(_filter.Trim())) return;

            foreach (string part in ConditionSplit.Split(_filter))
            {
                if (part.Trim().Length == 0) continue;
                var m = ConditionPattern.Match(part);
                if (m.Success)
                {
                    int col = ColumnIndex(m.Groups[1].Value.Trim());
                    double value;
                    if (col >= 0 && TryParseNumber(m.Groups[3].Value, out value))
                    {
                        _conditions.Add(new Condition { Column = col, Op = m.Groups[2].Value, Value = value });
                        continue;
                    }
                    if (col < 0) _filterError = "No column called \"" + m.Groups[1].Value.Trim() + "\".";
                }
                _conditions.Add(new Condition { Text = part.Trim() });
            }
        }

        private bool Passes(int row)
        {
            foreach (var cond in _conditions)
            {
                if (cond.Column >= 0)
                {
                    double v = _num[row][cond.Column];
                    if (double.IsNaN(v)) return false;
                    bool ok;
                    switch (cond.Op)
                    {
                        case "<": ok = v < cond.Value; break;
                        case "<=": ok = v <= cond.Value; break;
                        case ">": ok = v > cond.Value; break;
                        case ">=": ok = v >= cond.Value; break;
                        case "!=": ok = Math.Abs(v - cond.Value) > 1e-9; break;
                        default: ok = Math.Abs(v - cond.Value) <= 1e-9; break;
                    }
                    if (!ok) return false;
                    continue;
                }

                if (NameOf(row).IndexOf(cond.Text, StringComparison.OrdinalIgnoreCase) >= 0) continue;
                bool found = false;
                string[] cells = _text[row];
                for (int c = 0; c < cells.Length && !found; c++)
                {
                    if (!_columns[c].Hidden && cells[c] != null && cells[c].IndexOf(cond.Text, StringComparison.OrdinalIgnoreCase) >= 0) found = true;
                }
                if (!found) return false;
            }
            return true;
        }

        private string NameOf(int row)
        {
            var so = _assets[row];
            if (so == null) return "";
            return Host != null ? Host.DisplayName(so) : so.name;
        }

        private void EnsureOrder()
        {
            EnsureFresh();
            if (!_orderDirty) return;
            _orderDirty = false;
            _order.Clear();
            for (int i = 0; i < _assets.Count; i++)
            {
                if (_assets[i] != null && Passes(i)) _order.Add(i);
            }
            if (_sortCol != -1) _order.Sort(CompareRows);
        }

        private int CompareRows(int a, int b)
        {
            int r;
            if (_sortCol == -2)
            {
                r = string.Compare(NameOf(a), NameOf(b), StringComparison.OrdinalIgnoreCase);
            }
            else
            {
                double x = _num[a][_sortCol], y = _num[b][_sortCol];
                bool xn = double.IsNaN(x), yn = double.IsNaN(y);
                if (!xn || !yn)
                {
                    if (xn) return 1;           // empty values last, whichever direction
                    if (yn) return -1;
                    r = x.CompareTo(y);
                }
                else
                {
                    r = string.Compare(_text[a][_sortCol], _text[b][_sortCol], StringComparison.OrdinalIgnoreCase);
                }
            }
            if (r == 0) r = a.CompareTo(b);
            return _sortAsc ? r : -r;
        }

        // -----------------------------------------------------------------------------------------
        // Selection
        // -----------------------------------------------------------------------------------------

        private readonly HashSet<long> _selection = new HashSet<long>();
        private int _anchorRow = -1, _anchorCol = -1;   // display row and column the selection grew from
        private int _focusRow = -1, _focusCol = -1;

        private static long Key(int row, int col) { return ((long)row << 20) | (uint)col; }
        private static int KeyRow(long key) { return (int)(key >> 20); }
        private static int KeyCol(long key) { return (int)(key & 0xFFFFF); }

        public int SelectionCount { get { return _selection.Count; } }

        public void ClearSelection()
        {
            _selection.Clear();
            _anchorRow = _anchorCol = _focusRow = _focusCol = -1;
        }

        /// <summary>Selects one cell, or extends the selection to it (a rectangle from the anchor) or toggles it.</summary>
        public void SelectCell(int displayRow, int column, bool extend = false, bool toggle = false)
        {
            EnsureOrder();
            if (displayRow < 0 || displayRow >= _order.Count || column < 0 || column >= _columns.Count) return;

            if (extend && _anchorRow >= 0)
            {
                _selection.Clear();
                int r0 = Math.Min(_anchorRow, displayRow), r1 = Math.Max(_anchorRow, displayRow);
                int v0 = VisibleIndex(_anchorCol), v1 = VisibleIndex(column);
                int c0 = Math.Min(v0, v1), c1 = Math.Max(v0, v1);
                for (int r = r0; r <= r1 && r < _order.Count; r++)
                    for (int v = c0; v <= c1; v++)
                        _selection.Add(Key(_order[r], VisibleColumn(v)));
            }
            else if (toggle)
            {
                long k = Key(_order[displayRow], column);
                if (!_selection.Remove(k)) _selection.Add(k);
                _anchorRow = displayRow;
                _anchorCol = column;
            }
            else
            {
                _selection.Clear();
                _selection.Add(Key(_order[displayRow], column));
                _anchorRow = displayRow;
                _anchorCol = column;
            }
            _focusRow = displayRow;
            _focusCol = column;
        }

        public void SelectColumn(int column)
        {
            EnsureOrder();
            _selection.Clear();
            foreach (int row in _order) _selection.Add(Key(row, column));
            _anchorRow = 0;
            _anchorCol = column;
            _focusRow = 0;
            _focusCol = column;
        }

        private void SelectRow(int displayRow, bool toggle)
        {
            if (!toggle) _selection.Clear();
            int row = _order[displayRow];
            for (int c = 0; c < _columns.Count; c++)
            {
                if (!_columns[c].Hidden) _selection.Add(Key(row, c));
            }
            _anchorRow = _focusRow = displayRow;
            _anchorCol = _focusCol = FirstVisibleColumn();
        }

        public bool IsSelected(int displayRow, int column)
        {
            EnsureOrder();
            return _selection.Contains(Key(_order[displayRow], column));
        }

        /// <summary>The selected cells as text, tab-separated, rows in display order.</summary>
        public string CopySelection()
        {
            EnsureOrder();
            var rows = new List<int>();
            var cols = new List<int>();
            for (int d = 0; d < _order.Count; d++)
            {
                int row = _order[d];
                bool any = false;
                for (int c = 0; c < _columns.Count; c++)
                {
                    if (_selection.Contains(Key(row, c)))
                    {
                        any = true;
                        if (!cols.Contains(c)) cols.Add(c);
                    }
                }
                if (any) rows.Add(row);
            }
            cols.Sort((a, b) => VisibleIndex(a).CompareTo(VisibleIndex(b)));

            var sb = new StringBuilder();
            foreach (int row in rows)
            {
                for (int i = 0; i < cols.Count; i++)
                {
                    if (i > 0) sb.Append('\t');
                    if (_selection.Contains(Key(row, cols[i]))) sb.Append(Editable(cols[i]) ? EditText(row, cols[i]) : _text[row][cols[i]]);
                }
                sb.Append('\n');
            }
            return sb.ToString().TrimEnd('\n');
        }

        private bool Editable(int col) { return _columns[col].IsEditable; }

        /// <summary>The full-precision text a cell is edited as (the display rounds long decimals).</summary>
        private string EditText(int row, int col)
        {
            object v;
            Type t;
            var c = _columns[col];
            if (c.Path == null || !ValueWalker.TryGet(_assets[row], c.Path, out v, out t)) return _text[row][col];
            if (v is float) return ReflectionEngine.Num((float)v);
            if (v is double) return ReflectionEngine.Num((double)v);
            if (v is string) return (string)v;
            return Display(v);
        }

        private int FirstVisibleColumn()
        {
            for (int c = 0; c < _columns.Count; c++) if (!_columns[c].Hidden) return c;
            return -1;
        }

        private int VisibleIndex(int column)
        {
            int v = 0;
            for (int c = 0; c < _columns.Count; c++)
            {
                if (c == column) return v;
                if (!_columns[c].Hidden) v++;
            }
            return v;
        }

        private int VisibleColumn(int visibleIndex)
        {
            int v = 0;
            for (int c = 0; c < _columns.Count; c++)
            {
                if (_columns[c].Hidden) continue;
                if (v == visibleIndex) return c;
                v++;
            }
            return _columns.Count - 1;
        }

        /// <summary>Revert the selected cells that differ from what was last saved.</summary>
        private int RevertSelection()
        {
            int n = 0;
            foreach (long k in new List<long>(_selection))
            {
                int row = KeyRow(k), col = KeyCol(k);
                var c = _columns[col];
                var so = _assets[row];
                string baseline;
                if (c.Path == null || !_tracker.IsChanged(so, c.Path) || !_tracker.TryGetBaseline(so, c.Path, out baseline)) continue;
                object current;
                Type t;
                ValueWalker.TryGet(so, c.Path, out current, out t);
                if (Host != null) Host.RecordUndo(new[] { so }, "Revert " + c.Label);
                if (_tracker.RevertField(so, c.Path))
                {
                    _tracker.RecordField(so, c.Path, c.Label, ValueCodec.Format(current), baseline);
                    Touched(so, c.Path, null);
                    n++;
                }
            }
            return n;
        }

        // -----------------------------------------------------------------------------------------
        // Hidden columns, per type and per person
        // -----------------------------------------------------------------------------------------

        private void LoadHidden()
        {
            if (Type == null) return;
            string saved = PlayerPrefs.GetString(PrefPrefix + "boardHidden." + Type.FullName, "");
            if (saved.Length == 0) return;
            var hidden = new HashSet<string>(saved.Split('\n'));
            foreach (var c in _columns) c.Hidden = hidden.Contains(c.Path ?? ("=" + c.Label));
        }

        private void SaveHidden()
        {
            if (Type == null) return;
            var hidden = new List<string>();
            foreach (var c in _columns) if (c.Hidden) hidden.Add(c.Path ?? ("=" + c.Label));
            PlayerPrefs.SetString(PrefPrefix + "boardHidden." + Type.FullName, string.Join("\n", hidden.ToArray()));
        }

        // =========================================================================================
        // Drawing
        // =========================================================================================

        partial void DrawProTools(Rect bar, ref float x);
        partial void DrawProBars(Rect r, ref float y);
        partial void DrawBulkTools(Rect bar, ref float x);
        partial void AddProHeaderItems(List<OverlayMenuItem> items, int column);
        partial void AddProCellItems(List<OverlayMenuItem> items);
        partial void PasteBlock(string text, ref bool handled);

        private Vector2 _scroll;
        private bool _widthsReady;
        private float _nameWidth = 160f;
        private float _nextLive;
        private string _countLabel;
        private int _countShown = -1, _countTotal = -1;
        private List<OverlayMenuItem> _pendingMenu;
        private Rect _pendingAnchor;
        private string _status;        // a short note after an action, e.g. "Changed 12 cells"
        private float _statusUntil;

        // In-place editing
        private int _editRow = -1, _editCol = -1;   // asset row, column
        private string _editText;
        private bool _editFocusPending, _editSelectAll;
        private string _editError;

        private float RowH { get { return Host != null ? Mathf.Max(22f, Host.RowHeight) : 24f; } }

        internal const string ProCardBulkTitle = "Change many values at once";
        internal const string ProCardBulkBody =
            "Bulk Edit: select any cells - a whole column, a few rows - and type +10%, *1.5 or =20 to change them all in " +
            "one step, or spread a range evenly across them. One step to undo, and every change is marked.";
        internal const string ProCardFormulaTitle = "See the numbers that decide balance";
        internal const string ProCardFormulaBody =
            "Formula Columns: add columns such as DPS = damage / cooldown or time-to-kill = health / DPS. They update live " +
            "for every row, and you can sort and filter by them like any other column.";
        internal const string ProCardOutlierTitle = "Find the broken value before your players do";
        internal const string ProCardOutlierBody =
            "Outlier Check: highlights every value that is far out of line with the rest of its column - the typo that " +
            "makes one enemy ten times tougher stands out at a glance.";
        internal const string ProCardProfilesTitle = "Keep balance variants side by side";
        internal const string ProCardProfilesBody =
            "Profiles: save the values of a type as Easy, Normal or Hard, switch between them live, compare one with " +
            "the current values before applying it, or start a build with one for an A/B test.";
        internal const string ProCardPasteTitle = "Paste a block from a spreadsheet";
        internal const string ProCardPasteBody =
            "Pro pastes rows and columns copied from a spreadsheet straight into the table, one step to undo.";

        /// <summary>Draws the board into <paramref name="r"/>.</summary>
        /// <summary>Off when the host already painted the same background (the overlay, which fades).</summary>
        internal bool FillBackground = true;

        internal void Draw(Rect r)
        {
            BoardStyles.Ensure();
            Event e = Event.current;

            if (Host != null && Host.IsLive && e.type == EventType.Repaint && Time.realtimeSinceStartup >= _nextLive)
            {
                _nextLive = Time.realtimeSinceStartup + 0.5f;
                MarkVisibleStale();
            }
            EnsureOrder();
            if (_outliersOn && _outliersDirty) { _outliersDirty = false; ComputeOutliers(); }

            if (FillBackground) GUI.DrawTexture(r, BoardStyles.Tex(T.Bg1));
            float y = r.y;
            DrawToolbar(new Rect(r.x, y, r.width, ToolbarH));
            y += ToolbarH;
            DrawProBars(r, ref y);
            if (_selection.Count > 1)
            {
                DrawBulkBar(new Rect(r.x, y, r.width, BarH));
                y += BarH;
            }
            DrawTable(new Rect(r.x, y, r.width, r.yMax - y));
            HandleKeys(e);

            if (_pendingMenu != null && Host != null)
            {
                var items = _pendingMenu;
                _pendingMenu = null;
                Host.OpenMenu(_pendingAnchor, items);
            }
        }

        private void MarkVisibleStale()
        {
            int first = Mathf.Max(0, (int)(_scroll.y / RowH)), last = Mathf.Min(_order.Count - 1, first + 60);
            for (int d = first; d <= last; d++)
            {
                if (_order[d] != _editRow) { _stale[_order[d]] = true; _anyStale = true; }
            }
        }

        private void Menu(Rect anchor, List<OverlayMenuItem> items)
        {
            _pendingMenu = items;
            _pendingAnchor = anchor;
        }

        internal void ShowStatus(string text)
        {
            _status = text;
            _statusUntil = Time.realtimeSinceStartup + 4f;
        }

        // --- toolbar -----------------------------------------------------------------------------

        private void DrawToolbar(Rect r)
        {
            GUI.DrawTexture(new Rect(r.x, r.yMax - 1, r.width, 1), BoardStyles.Tex(T.Line));
            float x = r.x + 10;

            Rect f = new Rect(x, r.y + 7, Mathf.Clamp(r.width * 0.36f, 150f, 280f), 24);
            GUI.SetNextControlName(FilterControl);
            string next = GUI.TextField(f, _filter, BoardStyles.Input);
            if (next != _filter) Filter = next;
            DrawIcon(new Rect(f.x + 7, f.y + 6, 12, 12), "search", T.Text3);
            if (string.IsNullOrEmpty(_filter))
            {
                GUI.Label(f, "Filter: a name, or damage > 20", BoardStyles.Placeholder);
            }
            else if (IconButton(new Rect(f.xMax - 22, f.y + 3, 18, 18), "close", 10))
            {
                Filter = "";
                GUI.FocusControl(null);
            }
            x = f.xMax + 6;

            Rect cols = new Rect(x, r.y + 7, 28, 24);
            if (GUI.Button(cols, GUIContent.none, BoardStyles.Ghost)) Menu(cols, ColumnsMenu());
            DrawIcon(new Rect(cols.x + 7, cols.y + 6, 14, 14), "table", T.Text2);
            x = cols.xMax + 6;

            if (LiveDataEdition.IsPro) DrawProTools(r, ref x);
            else
            {
                x = LockedButton(new Rect(x, r.y + 7, 0, 24), "Formula", "plus", ProCardFormulaTitle, ProCardFormulaBody) + 6;
                x = LockedButton(new Rect(x, r.y + 7, 0, 24), "Outliers", "warning", ProCardOutlierTitle, ProCardOutlierBody) + 6;
                x = LockedButton(new Rect(x, r.y + 7, 0, 24), "Profiles", "layers", ProCardProfilesTitle, ProCardProfilesBody) + 6;
            }

            // Right: a note after an action, or how many rows are showing.
            string right;
            if (_status != null && Time.realtimeSinceStartup < _statusUntil) right = _status;
            else if (_filterError != null) right = _filterError;
            else right = CountLabel();
            Rect note = new Rect(x + 6, r.y, r.xMax - x - 16, r.height);
            // A narrow panel: drop the row count rather than draw half of it under the buttons.
            MeasureContent.text = right;
            if (right != CountLabel() || BoardStyles.Count.CalcSize(MeasureContent).x <= note.width)
                GUI.Label(note, right, _filterError != null && right == _filterError ? BoardStyles.Warn : BoardStyles.Count);
        }

        private static readonly GUIContent MeasureContent = new GUIContent();

        private string CountLabel()
        {
            if (_order.Count != _countShown || _assets.Count != _countTotal)
            {
                _countShown = _order.Count;
                _countTotal = _assets.Count;
                _countLabel = _countShown == _countTotal
                    ? _countTotal + (_countTotal == 1 ? " asset" : " assets")
                    : _countShown + " of " + _countTotal + " assets";
            }
            return _countLabel;
        }

        private List<OverlayMenuItem> ColumnsMenu()
        {
            var items = new List<OverlayMenuItem>();
            items.Add(new OverlayMenuItem
            {
                Label = "Show all columns", Icon = "eye",
                Run = () => { foreach (var c in _columns) c.Hidden = false; SaveHidden(); _widthsReady = false; }
            });
            items.Add(OverlayMenuItem.Divider);
            foreach (var column in _columns)
            {
                var c = column;
                items.Add(new OverlayMenuItem
                {
                    Label = c.Label, Checked = !c.Hidden,
                    Run = () => { c.Hidden = !c.Hidden; SaveHidden(); ClearSelection(); }
                });
            }
            return items;
        }

        /// <summary>A Pro tool shown in Lite: a working-looking button that explains itself.</summary>
        internal float LockedButton(Rect r, string label, string icon, string cardTitle, string cardBody)
        {
            float textW = BoardStyles.GhostText.CalcSize(new GUIContent(label)).x;
            r.width = 10 + (icon != null ? 18 : 0) + textW + 6 + 30 + 8;
            if (GUI.Button(r, GUIContent.none, BoardStyles.Ghost) && Host != null) Host.ShowProCard(cardTitle, cardBody);
            float x = r.x + 10;
            if (icon != null) { DrawIcon(new Rect(x, r.y + 6, 12, 12), icon, T.Text2); x += 18; }
            GUI.Label(new Rect(x, r.y, textW + 4, r.height), label, BoardStyles.GhostText);
            x += textW + 6;
            GUI.Label(new Rect(x, r.y + 5, 30, 14), "PRO", BoardStyles.ProPill);
            return r.xMax;
        }

        internal float ToolButton(Rect r, string label, string icon, bool active, out bool clicked)
        {
            var textStyle = active ? BoardStyles.ActiveText : BoardStyles.GhostText;   // bold when active: measure that
            float textW = textStyle.CalcSize(new GUIContent(label)).x;
            r.width = 10 + (icon != null ? 18 : 0) + textW + 10;
            clicked = GUI.Button(r, GUIContent.none, active ? BoardStyles.Active : BoardStyles.Ghost);
            float x = r.x + 10;
            if (icon != null) { DrawIcon(new Rect(x, r.y + 6, 12, 12), icon, active ? T.ProText : T.Text2); x += 18; }
            GUI.Label(new Rect(x, r.y, textW + 4, r.height), label, textStyle);
            return r.xMax;
        }

        // --- bulk bar ----------------------------------------------------------------------------

        private void DrawBulkBar(Rect r)
        {
            GUI.DrawTexture(r, BoardStyles.Tex(T.Bg2));
            GUI.DrawTexture(new Rect(r.x, r.yMax - 1, r.width, 1), BoardStyles.Tex(T.Line));
            float x = r.x + 10;
            GUI.Label(new Rect(x, r.y, 90, r.height), _selection.Count + " cells", BoardStyles.BarLabel);
            x += 80;

            if (LiveDataEdition.IsPro) DrawBulkTools(r, ref x);
            else
            {
                Rect field = new Rect(x, r.y + 5, 150, 24);
                if (GUI.Button(field, GUIContent.none, BoardStyles.Input) && Host != null) Host.ShowProCard(ProCardBulkTitle, ProCardBulkBody);
                GUI.Label(field, "+10%, *1.5, =20", BoardStyles.Placeholder);
                x = LockedButton(new Rect(field.xMax + 6, r.y + 5, 0, 24), "Apply", null, ProCardBulkTitle, ProCardBulkBody) + 6;
                x = LockedButton(new Rect(x, r.y + 5, 0, 24), "Spread", null, ProCardBulkTitle, ProCardBulkBody) + 6;
            }

            bool copy;
            x = ToolButton(new Rect(x, r.y + 5, 0, 24), "Copy", "copy", false, out copy) + 6;
            if (copy) { GUIUtility.systemCopyBuffer = CopySelection(); ShowStatus("Copied " + _selection.Count + " cells"); }

            if (IconButton(new Rect(r.xMax - 30, r.y + 7, 20, 20), "close", 10)) ClearSelection();
        }

        // --- table -------------------------------------------------------------------------------

        private readonly List<int> _visCols = new List<int>();
        private readonly List<float> _visX = new List<float>();

        private void EnsureWidths()
        {
            if (_widthsReady) return;
            _widthsReady = true;

            float nameW = 90f;
            int sample = Mathf.Min(_assets.Count, 40);
            for (int i = 0; i < sample; i++)
            {
                nameW = Mathf.Max(nameW, BoardStyles.Name.CalcSize(new GUIContent(NameOf(i))).x + 24f);
            }
            _nameWidth = Mathf.Min(nameW, 230f);

            for (int c = 0; c < _columns.Count; c++)
            {
                var col = _columns[c];
                if (col.Width > 0f) continue;   // kept from before a rebuild, or set by hand
                float w = BoardStyles.Header.CalcSize(new GUIContent(col.Header)).x + 26f;
                float min, max;
                Type t = col.Type;
                if (col.IsNumeric || col.IsFormula) { min = 64f; max = 150f; }
                else if (t == typeof(bool)) { min = 52f; max = 120f; }
                else { min = 90f; max = 230f; }
                if (!col.IsNumeric && !col.IsFormula && t != typeof(bool))
                {
                    for (int i = 0; i < sample; i++)
                    {
                        string s = _text[i][c];
                        if (!string.IsNullOrEmpty(s)) w = Mathf.Max(w, BoardStyles.Cell.CalcSize(new GUIContent(s)).x + 18f);
                    }
                }
                col.Width = Mathf.Clamp(w, min, max);
            }
        }

        private int _resizing = -1;
        private float _resizeStartX, _resizeStartW;
        private Rect _dataView;

        private void DrawTable(Rect r)
        {
            Event e = Event.current;
            EnsureWidths();
            float rowH = RowH;
            float nameW = Mathf.Min(_nameWidth, Mathf.Max(90f, r.width * 0.4f));

            if (_assets.Count == 0)
            {
                GUI.Label(new Rect(r.x, r.y + 30, r.width, 40), "No assets of this type.", BoardStyles.Hint);
                return;
            }

            _visCols.Clear();
            _visX.Clear();
            float contentW = 0f;
            for (int c = 0; c < _columns.Count; c++)
            {
                if (_columns[c].Hidden) continue;
                _visCols.Add(c);
                _visX.Add(contentW);
                contentW += _columns[c].Width;
            }
            float contentH = _order.Count * rowH;

            Rect head = new Rect(r.x, r.y, r.width, HeaderH);
            Rect body = new Rect(r.x, r.y + HeaderH, r.width, r.height - HeaderH);
            Rect dataView = new Rect(body.x + nameW, body.y, body.width - nameW, body.height);
            bool hBar = contentW > dataView.width;
            bool vBar = contentH > dataView.height - (hBar ? 15f : 0f);
            if (vBar && !hBar) hBar = contentW > dataView.width - 15f;
            float viewW = dataView.width - (vBar ? 15f : 0f), viewH = dataView.height - (hBar ? 15f : 0f);
            _dataView = dataView;

            GUI.DrawTexture(head, BoardStyles.Tex(T.Bg0));

            // Scrolling over the frozen name column scrolls the rows too.
            Rect nameArea = new Rect(body.x, body.y, nameW, viewH);
            if (e.type == EventType.ScrollWheel && nameArea.Contains(e.mousePosition))
            {
                _scroll.y = Mathf.Clamp(_scroll.y + e.delta.y * 20f, 0f, Mathf.Max(0f, contentH - viewH));
                e.Use();
            }

            // ---- cells ----
            // Room after the last column when the table scrolls sideways, so its edge can still be
            // dragged wider once it reaches the right side.
            float scrollW = hBar ? contentW + 240f : contentW;
            _scroll = GUI.BeginScrollView(dataView, _scroll, new Rect(0, 0, Mathf.Max(scrollW, 1f), Mathf.Max(contentH, 1f)), hBar, vBar);
            int first = Mathf.Max(0, (int)(_scroll.y / rowH));
            int last = Mathf.Min(_order.Count - 1, (int)((_scroll.y + viewH) / rowH));
            float left = _scroll.x, right = _scroll.x + viewW;

            for (int d = first; d <= last; d++)
            {
                int row = _order[d];
                float y = d * rowH;
                if ((d & 1) == 1) GUI.DrawTexture(new Rect(left, y, viewW, rowH), BoardStyles.Tex(BoardStyles.Stripe));
                for (int v = 0; v < _visCols.Count; v++)
                {
                    float x = _visX[v];
                    int c = _visCols[v];
                    float w = _columns[c].Width;
                    if (x + w < left || x > right) continue;
                    DrawCell(new Rect(x, y, w, rowH), row, c, d);
                }
            }

            Rect viewport = new Rect(_scroll.x, _scroll.y, viewW, viewH);
            if (e.type == EventType.MouseDown && viewport.Contains(e.mousePosition) && _resizing < 0)
            {
                int d = (int)(e.mousePosition.y / rowH);
                int v = _visX.Count - 1;
                while (v >= 0 && _visX[v] > e.mousePosition.x) v--;
                if (d >= 0 && d < _order.Count && v >= 0 && e.mousePosition.x < contentW)
                {
                    int c = _visCols[v];
                    Rect cell = new Rect(_visX[v], d * rowH, _columns[c].Width, rowH);
                    OnCellClick(e, d, c, cell);
                }
            }
            DrawEditField(rowH);
            GUI.EndScrollView();

            // ---- frozen name column ----
            GUI.BeginGroup(nameArea);
            for (int d = first; d <= last; d++)
            {
                DrawNameCell(new Rect(0, d * rowH - _scroll.y, nameW, rowH), d, e);
            }
            GUI.EndGroup();
            GUI.DrawTexture(new Rect(body.x + nameW - 1, r.y, 1, r.height), BoardStyles.Tex(T.Line));

            // ---- headers ----
            DrawNameHeader(new Rect(r.x, r.y, nameW, HeaderH), e);
            GUI.BeginGroup(new Rect(dataView.x, r.y, viewW, HeaderH));
            for (int v = 0; v < _visCols.Count; v++)
            {
                float x = _visX[v] - _scroll.x;
                int c = _visCols[v];
                float w = _columns[c].Width;
                if (x + w < 0 || x > viewW) continue;
                DrawHeaderCell(new Rect(x, 0, w, HeaderH), c, e, dataView.x - _scroll.x + _visX[v], r.y);
            }
            GUI.EndGroup();
            GUI.DrawTexture(new Rect(r.x, r.y + HeaderH - 1, r.width, 1), BoardStyles.Tex(T.Line));

            if (_order.Count == 0)
            {
                GUI.Label(new Rect(body.x, body.y + 20, body.width, 40), "No rows match the filter.", BoardStyles.Hint);
            }

            // Column resizing continues while the pointer is anywhere.
            if (_resizing >= 0)
            {
                if (e.type == EventType.MouseDrag)
                {
                    _columns[_resizing].Width = Mathf.Clamp(_resizeStartW + e.mousePosition.x - _resizeStartX, 40f, 600f);
                    e.Use();
                }
                else if (e.rawType == EventType.MouseUp)
                {
                    _resizing = -1;
                    e.Use();
                }
            }
        }

        private void DrawCell(Rect r, int row, int col, int displayRow)
        {
            var c = _columns[col];
            bool selected = _selection.Contains(Key(row, col));
            if (_outliersOn && _outlier != null && _outlier[row] != null && _outlier[row][col])
            {
                GUI.DrawTexture(r, BoardStyles.Tex(BoardStyles.OutlierBg));
                GUI.DrawTexture(new Rect(r.xMax - 7, r.y + 3, 4, 4), BoardStyles.Tex(T.Danger));
            }
            if (selected) GUI.DrawTexture(r, BoardStyles.Tex(T.AccentSoft));
            if (c.Path != null && _tracker.IsChanged(_assets[row], c.Path))
            {
                GUI.DrawTexture(new Rect(r.x + 1, r.y + 3, 2, r.height - 6), BoardStyles.Tex(T.Changed));
            }
            GUI.DrawTexture(new Rect(r.xMax - 1, r.y, 1, r.height), BoardStyles.Tex(BoardStyles.Grid));

            if (row == _editRow && col == _editCol) return;   // the edit field draws itself

            string text = _text[row][col];
            if (c.Type == typeof(bool) && !c.IsFormula)
            {
                bool on = _num[row][col] > 0.5;
                Rect box = new Rect(r.x + 10, r.y + (r.height - 14) * 0.5f, 14, 14);
                GUI.DrawTexture(box, BoardStyles.Tex(c.IsEditable ? T.Bg3 : T.Bg2));
                if (on) DrawIcon(new Rect(box.x + 1, box.y + 1, 12, 12), "check", c.IsEditable ? T.Accent : T.Text3);
                return;
            }
            if (c.Type == typeof(Color))
            {
                object v;
                Type t;
                if (ValueWalker.TryGet(_assets[row], c.Path, out v, out t) && v is Color)
                {
                    Rect sw = new Rect(r.x + 8, r.y + (r.height - 12) * 0.5f, 18, 12);
                    GUI.DrawTexture(sw, BoardStyles.Tex(T.Line));
                    var old = GUI.color;
                    GUI.color = (Color)v * old;
                    GUI.DrawTexture(new Rect(sw.x + 1, sw.y + 1, sw.width - 2, sw.height - 2), Texture2D.whiteTexture);
                    GUI.color = old;
                    GUI.Label(new Rect(r.x + 24, r.y, r.width - 24, r.height), text, BoardStyles.CellDim);
                    return;
                }
            }

            GUIStyle style;
            if (c.IsNumeric || c.IsFormula) style = c.IsEditable ? BoardStyles.CellNum : BoardStyles.CellNumDim;
            else style = c.IsEditable ? BoardStyles.Cell : BoardStyles.CellDim;
            if (c.IsFormula && c.Error != null) text = "error";
            GUI.Label(r, text, style);
            if (c.Type.IsEnum && c.IsEditable && selected) DrawIcon(new Rect(r.xMax - 16, r.y + (r.height - 9) * 0.5f, 9, 9), "chevron_down", T.Text3);
        }

        private void DrawNameCell(Rect r, int displayRow, Event e)
        {
            int row = _order[displayRow];
            var so = _assets[row];
            if ((displayRow & 1) == 1) GUI.DrawTexture(r, BoardStyles.Tex(BoardStyles.Stripe));

            bool rowSelected = false;
            for (int c = 0; c < _columns.Count && !rowSelected; c++) rowSelected = _selection.Contains(Key(row, c));
            if (rowSelected) GUI.DrawTexture(new Rect(r.x, r.y, 3, r.height), BoardStyles.Tex(T.Accent));
            if (_tracker.IsDirty(so)) DrawIcon(new Rect(r.xMax - 16, r.y + (r.height - 7) * 0.5f, 7, 7), "dot", T.Changed);

            GUI.Label(new Rect(r.x + 4, r.y, r.width - 22, r.height), Host != null ? Host.DisplayName(so) : so.name, BoardStyles.Name);

            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
            {
                CommitEdit();
                if (e.button == 1)
                {
                    var items = new List<OverlayMenuItem>
                    {
                        new OverlayMenuItem { Label = "Open " + (Host != null ? Host.DisplayName(so) : so.name), Icon = "external", Run = () => { if (Host != null) Host.Open(so); } },
                        new OverlayMenuItem { Label = "Select this row", Icon = "table", Run = () => SelectRow(IndexOfRow(row), false) }
                    };
                    Menu(new Rect(r.x + e.mousePosition.x, _dataView.y + r.y, 1, 1), items);
                }
                else if (e.clickCount == 2)
                {
                    if (Host != null) Host.Open(so);
                }
                else
                {
                    SelectRow(displayRow, e.control || e.command);
                }
                e.Use();
            }
        }

        private int IndexOfRow(int row)
        {
            return _order.IndexOf(row);
        }

        private void DrawNameHeader(Rect r, Event e)
        {
            GUI.Label(new Rect(r.x + 8, r.y, r.width - 24, r.height), "Asset", BoardStyles.Header);
            if (_sortCol == -2) DrawIcon(new Rect(r.xMax - 18, r.y + 8, 10, 10), _sortAsc ? "chevron_up" : "chevron_down", T.Accent);
            if (e.type == EventType.MouseDown && e.button == 0 && r.Contains(e.mousePosition))
            {
                CycleSort(-2);
                e.Use();
            }
        }

        private void DrawHeaderCell(Rect r, int col, Event e, float anchorX, float anchorY)
        {
            var c = _columns[col];
            bool numeric = c.IsNumeric || c.IsFormula;
            GUIStyle style = c.IsFormula ? BoardStyles.HeaderFormula : BoardStyles.Header;
            if (numeric) style = c.IsFormula ? BoardStyles.HeaderFormulaNum : BoardStyles.HeaderNum;

            bool sorted = _sortCol == col;
            // The arrow sits at the column's right end, inside its divider: on the left of a right-aligned
            // header it read as the previous column's.
            Rect label = new Rect(r.x, r.y, r.width - (sorted ? 14 : 0), r.height);
            GUI.Label(label, c.Header, style);
            if (sorted) DrawIcon(new Rect(r.xMax - 16, r.y + 8, 10, 10), _sortAsc ? "chevron_up" : "chevron_down", T.Accent);
            GUI.DrawTexture(new Rect(r.xMax - 1, r.y + 5, 1, r.height - 10), BoardStyles.Tex(T.Line));

            // Drag the right edge to resize.
            Rect edge = new Rect(r.xMax - 4, r.y, 8, r.height);
#if UNITY_EDITOR
            UnityEditor.EditorGUIUtility.AddCursorRect(edge, UnityEditor.MouseCursor.ResizeHorizontal);
#endif
            if (e.type == EventType.MouseDown && e.button == 0 && edge.Contains(e.mousePosition))
            {
                if (e.clickCount == 2)
                {
                    // Double-click the edge: back to the width that fits the content.
                    c.Width = 0f;
                    _widthsReady = false;
                    _resizing = -1;
                    e.Use();
                    return;
                }
                _resizing = col;
                // The drag is measured outside this header group, so record where it starts in the same
                // space. Recorded in the group's own space, the width jumped by the group's offset on
                // every click.
                _resizeStartX = e.mousePosition.x + (anchorX - r.x);
                _resizeStartW = c.Width;
                e.Use();
                return;
            }

            if (e.type == EventType.MouseDown && r.Contains(e.mousePosition))
            {
                CommitEdit();
                if (e.button == 1) Menu(new Rect(anchorX + e.mousePosition.x - r.x, anchorY + r.height, 1, 1), HeaderMenu(col));
                else CycleSort(col);
                e.Use();
            }
        }

        private void CycleSort(int col)
        {
            if (_sortCol != col) SortBy(col, col == -2 || !(_columns[col].IsNumeric || _columns[col].IsFormula));
            else if (_sortAsc == (col == -2 || !(_columns[col].IsNumeric || _columns[col].IsFormula))) SortBy(col, !_sortAsc);
            else SortBy(-1, true);
        }

        /// <summary>Every column back to the width that fits its content.</summary>
        public void ResetWidths()
        {
            foreach (var column in _columns) column.Width = 0f;
            _widthsReady = false;
        }

        private List<OverlayMenuItem> HeaderMenu(int col)
        {
            var c = _columns[col];
            var items = new List<OverlayMenuItem>
            {
                new OverlayMenuItem { Label = "Sort ascending", Icon = "chevron_up", Checked = _sortCol == col && _sortAsc, Run = () => SortBy(col, true) },
                new OverlayMenuItem { Label = "Sort descending", Icon = "chevron_down", Checked = _sortCol == col && !_sortAsc, Run = () => SortBy(col, false) },
                OverlayMenuItem.Divider,
                new OverlayMenuItem { Label = "Select column", Icon = "table", Run = () => SelectColumn(col) },
                new OverlayMenuItem { Label = "Hide column", Icon = "eye", Run = () => { c.Hidden = true; SaveHidden(); ClearSelection(); } },
                new OverlayMenuItem { Label = "Reset column widths", Icon = "revert", Run = ResetWidths },
            };
            if (LiveDataEdition.IsPro) AddProHeaderItems(items, col);
            else
            {
                items.Add(OverlayMenuItem.Divider);
                items.Add(new OverlayMenuItem { Label = "Add a formula column…", Icon = "plus", Pro = true, ProTitle = ProCardFormulaTitle, ProBody = ProCardFormulaBody });
            }
            return items;
        }

        private void OnCellClick(Event e, int displayRow, int col, Rect cell)
        {
            var c = _columns[col];
            int row = _order[displayRow];
            if (_editRow >= 0 && (row != _editRow || col != _editCol)) CommitEdit();
            else if (row == _editRow && col == _editCol) return;     // a click inside the edit field

            if (e.button == 1)
            {
                if (!_selection.Contains(Key(row, col))) SelectCell(displayRow, col);
                Menu(new Rect(_dataView.x - _scroll.x + e.mousePosition.x, _dataView.y - _scroll.y + e.mousePosition.y, 1, 1), CellMenu(displayRow, col));
                e.Use();
                return;
            }

            bool plain = !e.shift && !e.control && !e.command;
            if (plain && c.Type == typeof(bool) && c.IsEditable && !c.IsFormula)
            {
                Rect box = new Rect(cell.x + 6, cell.y, 24, cell.height);
                if (box.Contains(e.mousePosition) || e.clickCount == 2)
                {
                    SelectCell(displayRow, col);
                    TrySetRow(row, col, _num[row][col] > 0.5 ? "false" : "true", out _editError);
                    e.Use();
                    return;
                }
            }

            if (e.clickCount == 2 && plain)
            {
                SelectCell(displayRow, col);
                BeginEdit(displayRow, col, null);
            }
            else
            {
                SelectCell(displayRow, col, e.shift, e.control || e.command);
            }
            e.Use();
        }

        private List<OverlayMenuItem> CellMenu(int displayRow, int col)
        {
            var c = _columns[col];
            var so = RowAsset(displayRow);
            bool single = _selection.Count <= 1;
            var items = new List<OverlayMenuItem>();
            if (single && c.IsEditable) items.Add(new OverlayMenuItem { Label = "Edit", Icon = "info", Run = () => BeginEdit(displayRow, col, null) });
            items.Add(new OverlayMenuItem { Label = single ? "Copy" : "Copy " + _selection.Count + " cells", Icon = "copy", Run = () => GUIUtility.systemCopyBuffer = CopySelection() });
            string clip = GUIUtility.systemCopyBuffer ?? "";
            bool block = clip.IndexOf('\t') >= 0 || clip.Trim().IndexOf('\n') >= 0;
            if (block && !LiveDataEdition.IsPro)
            {
                items.Add(new OverlayMenuItem { Label = "Paste block", Icon = "paste", Pro = true, ProTitle = ProCardPasteTitle, ProBody = ProCardPasteBody });
            }
            else
            {
                items.Add(new OverlayMenuItem { Label = "Paste", Icon = "paste", Enabled = clip.Length > 0, Run = Paste });
            }

            bool anyChanged = false;
            foreach (long k in _selection)
            {
                var sc = _columns[KeyCol(k)];
                if (sc.Path != null && _tracker.IsChanged(_assets[KeyRow(k)], sc.Path)) { anyChanged = true; break; }
            }
            if (anyChanged) items.Add(new OverlayMenuItem { Label = single ? "Revert" : "Revert changed cells", Icon = "revert", Run = () => RevertSelection() });
            if (LiveDataEdition.IsPro) AddProCellItems(items);

            items.Add(OverlayMenuItem.Divider);
            if (so != null) items.Add(new OverlayMenuItem { Label = "Open " + (Host != null ? Host.DisplayName(so) : so.name), Icon = "external", Run = () => { if (Host != null) Host.Open(so); } });
            if (c.Path != null) items.Add(new OverlayMenuItem { Label = "Copy field path", Icon = "copy", Run = () => GUIUtility.systemCopyBuffer = c.Path });
            if (c.Path != null && so != null && Host != null && Host.CanWatch)
                items.Add(new OverlayMenuItem { Label = "Watch this value", Icon = "graph", Run = () => Host.Watch(so, c.Path, c.Label) });
            return items;
        }

        private void Paste()
        {
            string clip = GUIUtility.systemCopyBuffer ?? "";
            bool block = clip.IndexOf('\t') >= 0 || clip.Trim().IndexOf('\n') >= 0;
            if (block)
            {
                bool handled = false;
                PasteBlock(clip, ref handled);
                if (!handled && Host != null) Host.ShowProCard(ProCardPasteTitle, ProCardPasteBody);
                return;
            }
            if (_focusRow < 0 || _focusCol < 0) return;
            string error;
            if (_selection.Count <= 1)
            {
                if (!TrySetCell(_focusRow, _focusCol, clip.Trim(), out error)) ShowStatus(error);
                return;
            }
            // One value into several cells is a bulk edit.
            bool done = false;
            PasteBlock(clip, ref done);
            if (!done && Host != null) Host.ShowProCard(ProCardBulkTitle, ProCardBulkBody);
        }

        // --- editing -----------------------------------------------------------------------------

        private void BeginEdit(int displayRow, int col, string typed)
        {
            var c = _columns[col];
            int row = _order[displayRow];
            if (!c.IsEditable)
            {
                ShowStatus(c.IsFormula ? c.Label + " is calculated" : c.Label + " is edited in the asset itself");
                return;
            }
            if (c.Type.IsEnum)
            {
                OpenEnumMenu(displayRow, col);
                return;
            }
            if (c.Type == typeof(bool))
            {
                TrySetRow(row, col, _num[row][col] > 0.5 ? "false" : "true", out _editError);
                return;
            }
            _editRow = row;
            _editCol = col;
            _editText = typed ?? EditText(row, col);
            _editSelectAll = typed == null;
            _editFocusPending = true;
            _editError = null;
        }

        private void OpenEnumMenu(int displayRow, int col)
        {
            var c = _columns[col];
            int row = _order[displayRow];
            string current = _text[row][col];
            var items = new List<OverlayMenuItem>();
            foreach (string name in Enum.GetNames(c.Type))
            {
                string n = name;
                items.Add(new OverlayMenuItem
                {
                    Label = n, Checked = n == current,
                    Run = () => { string err; TrySetRow(row, col, n, out err); }
                });
            }
            float x = _dataView.x - _scroll.x + _visX[Mathf.Max(0, _visCols.IndexOf(col))];
            float y = _dataView.y - _scroll.y + (displayRow + 1) * RowH;
            Menu(new Rect(x, y, c.Width, 1), items);
        }

        private bool _editPlaceCaret;

        private void DrawEditField(float rowH)
        {
            if (_editRow < 0) return;
            int d = _order.IndexOf(_editRow);
            int v = _visCols.IndexOf(_editCol);
            if (d < 0 || v < 0) { CancelEdit(); return; }

            Event e = Event.current;
            bool focused = GUI.GetNameOfFocusedControl() == EditControl;
            if (focused && e.type == EventType.KeyDown)
            {
                if (e.keyCode == KeyCode.Return || e.keyCode == KeyCode.KeypadEnter)
                {
                    e.Use();
                    if (CommitEdit()) MoveFocus(1, 0);
                    return;
                }
                if (e.keyCode == KeyCode.Escape)
                {
                    e.Use();
                    CancelEdit();
                    return;
                }
                if (e.keyCode == KeyCode.Tab)
                {
                    e.Use();
                    if (CommitEdit()) MoveFocus(0, e.shift ? -1 : 1);
                    return;
                }
            }

            Rect r = new Rect(_visX[v], d * rowH, _columns[_editCol].Width, rowH);
            GUI.SetNextControlName(EditControl);
            _editText = GUI.TextField(new Rect(r.x + 1, r.y + 1, r.width - 2, r.height - 2), _editText ?? "", BoardStyles.Edit);

            if (_editFocusPending)
            {
                GUI.FocusControl(EditControl);
                if (e.type == EventType.Repaint)
                {
                    _editFocusPending = false;
                    _editPlaceCaret = true;
                }
            }
            else if (_editPlaceCaret && focused)
            {
                // Started with Enter or a double-click: everything selected, so typing replaces it.
                // Started by typing: the caret after the first character.
                var te = GUIUtility.GetStateObject(typeof(TextEditor), GUIUtility.keyboardControl) as TextEditor;
                if (te != null)
                {
                    if (_editSelectAll) te.SelectAll();
                    else te.MoveTextEnd();
                }
                _editPlaceCaret = false;
            }
            else if (!focused && e.type == EventType.Repaint)
            {
                // Focus went elsewhere - another field, another window. Keep what was typed.
                CommitEdit();
            }
        }

        /// <summary>Writes the cell being edited. False (and the field stays open) if it can't be read.</summary>
        private bool CommitEdit()
        {
            if (_editRow < 0) return true;
            int row = _editRow, col = _editCol;
            string text = _editText;
            _editRow = _editCol = -1;
            GUI.FocusControl(null);
            string error;
            if (text != EditText(row, col) && !TrySetRow(row, col, text, out error))
            {
                ShowStatus(error);
                return false;
            }
            return true;
        }

        private void CancelEdit()
        {
            if (_editRow < 0) return;
            _editRow = _editCol = -1;
            _editFocusPending = _editPlaceCaret = false;
            GUI.FocusControl(null);
        }

        private void MoveFocus(int rows, int cols)
        {
            if (_focusRow < 0 || _focusCol < 0) return;
            int d = Mathf.Clamp(_focusRow + rows, 0, _order.Count - 1);
            int v = Mathf.Clamp(VisibleIndex(_focusCol) + cols, 0, _visCols.Count - 1);
            SelectCell(d, VisibleColumn(v));
            ScrollTo(d, VisibleColumn(v));
        }

        private void ScrollTo(int displayRow, int col)
        {
            float rowH = RowH;
            float viewH = _dataView.height - 15f, viewW = _dataView.width - 15f;
            float y = displayRow * rowH;
            if (y < _scroll.y) _scroll.y = y;
            else if (y + rowH > _scroll.y + viewH) _scroll.y = y + rowH - viewH;
            int v = _visCols.IndexOf(col);
            if (v < 0) return;
            float x = _visX[v], w = _columns[col].Width;
            if (x < _scroll.x) _scroll.x = x;
            else if (x + w > _scroll.x + viewW) _scroll.x = x + w - viewW;
        }

        /// <summary>
        /// Keys act on the selection only while no text field has the keyboard, so typing in the
        /// filter, or in any other field, never edits a cell.
        /// </summary>
        private void HandleKeys(Event e)
        {
            if (e.type != EventType.KeyDown || _editRow >= 0 || _selection.Count == 0 || GUIUtility.keyboardControl != 0) return;
            if (_focusRow < 0 || _focusCol < 0 || _focusRow >= _order.Count) return;

            bool cmd = e.control || e.command;
            switch (e.keyCode)
            {
                case KeyCode.UpArrow: MoveFocus(-1, 0); e.Use(); return;
                case KeyCode.DownArrow: MoveFocus(1, 0); e.Use(); return;
                case KeyCode.LeftArrow: MoveFocus(0, -1); e.Use(); return;
                case KeyCode.RightArrow: MoveFocus(0, 1); e.Use(); return;
                case KeyCode.Tab: MoveFocus(0, e.shift ? -1 : 1); e.Use(); return;
                case KeyCode.Escape: ClearSelection(); e.Use(); return;
                case KeyCode.Return:
                case KeyCode.KeypadEnter:
                case KeyCode.F2:
                    BeginEdit(_focusRow, _focusCol, null);
                    e.Use();
                    return;
                case KeyCode.C:
                    if (cmd) { GUIUtility.systemCopyBuffer = CopySelection(); ShowStatus("Copied"); e.Use(); }
                    return;
                case KeyCode.V:
                    if (cmd) { Paste(); e.Use(); }
                    return;
            }

            // Typing into a selected cell starts editing it with that character.
            char ch = e.character;
            if (cmd || ch == 0 || _selection.Count != 1) return;
            var c = _columns[_focusCol];
            if (!c.IsEditable) return;
            bool starts = c.IsNumeric ? (char.IsDigit(ch) || "+-*/=.,x(".IndexOf(ch) >= 0)
                                      : c.Type == typeof(string) && !char.IsControl(ch);
            if (starts)
            {
                BeginEdit(_focusRow, _focusCol, ch.ToString());
                e.Use();
            }
        }

        // --- small drawing helpers ---------------------------------------------------------------

        internal void DrawIcon(Rect r, string name, Color tint)
        {
            if (Host == null || Event.current.type != EventType.Repaint) return;
            var tex = Host.Icon(name);
            if (tex == null) return;
            var old = GUI.color;
            GUI.color = new Color(tint.r, tint.g, tint.b, tint.a * old.a);
            GUI.DrawTexture(r, tex);
            GUI.color = old;
        }

        internal bool IconButton(Rect r, string icon, float size)
        {
            bool clicked = GUI.Button(r, GUIContent.none, BoardStyles.IconButton);
            DrawIcon(new Rect(r.x + (r.width - size) * 0.5f, r.y + (r.height - size) * 0.5f, size, size), icon,
                     r.Contains(Event.current.mousePosition) ? T.Text : T.Text3);
            return clicked;
        }
    }

    /// <summary>The board's look, shared by every host. Colours come from <see cref="LiveDataTheme"/>.</summary>
    internal static class BoardStyles
    {
        public static readonly Color Stripe = new Color(1f, 1f, 1f, 0.018f);
        public static readonly Color Grid = new Color(1f, 1f, 1f, 0.035f);
        public static readonly Color OutlierBg = new Color(0.898f, 0.325f, 0.294f, 0.20f);

        public static GUIStyle Cell, CellDim, CellNum, CellNumDim, Name, Header, HeaderNum, HeaderFormula, HeaderFormulaNum;
        public static GUIStyle Input, Placeholder, Edit, Ghost, GhostText, Active, ActiveText, Accent, AccentText, IconButton;
        public static GUIStyle ProPill, Count, Warn, WarnLeft, Hint, BarLabel, Title, Body, Field, FieldPlaceholder, AccentTextDim, Sub;

        private static readonly Dictionary<Color, Texture2D> Textures = new Dictionary<Color, Texture2D>();
        private static Texture2D _probe;

        public static Texture2D Tex(Color c)
        {
            Texture2D t;
            if (Textures.TryGetValue(c, out t) && t != null) return t;
            t = new Texture2D(1, 1, TextureFormat.RGBA32, false) { hideFlags = HideFlags.HideAndDontSave, name = "LiveData Board" };
            t.SetPixel(0, 0, c);
            t.Apply();
            Textures[c] = t;
            return t;
        }

        public static void Ensure()
        {
            // Textures made at runtime can be destroyed under us (a scene unload, a domain reload in
            // the editor), and a style whose background is gone draws nothing - so rebuild then.
            if (Cell != null && _probe != null) return;
            _probe = Tex(T.Bg2);

            var baseLabel = new GUIStyle(GUIStyle.none)
            {
                fontSize = 12, alignment = TextAnchor.MiddleLeft, clipping = TextClipping.Clip,
                padding = new RectOffset(8, 8, 0, 0), wordWrap = false, richText = false
            };
            if (GUI.skin != null && GUI.skin.label != null) baseLabel.font = GUI.skin.label.font;
            baseLabel.normal.textColor = T.Text;

            Cell = new GUIStyle(baseLabel);
            CellDim = new GUIStyle(baseLabel) { normal = { textColor = T.Text2 } };
            CellNum = new GUIStyle(baseLabel) { alignment = TextAnchor.MiddleRight };
            CellNumDim = new GUIStyle(CellNum) { normal = { textColor = T.Text2 } };
            Name = new GUIStyle(baseLabel) { fontStyle = FontStyle.Bold, padding = new RectOffset(8, 4, 0, 0) };

            Header = new GUIStyle(baseLabel) { fontSize = 11, fontStyle = FontStyle.Bold, normal = { textColor = T.Text2 } };
            HeaderNum = new GUIStyle(Header) { alignment = TextAnchor.MiddleRight };
            HeaderFormula = new GUIStyle(Header) { normal = { textColor = T.Accent } };
            HeaderFormulaNum = new GUIStyle(HeaderNum) { normal = { textColor = T.Accent } };

            Input = new GUIStyle(baseLabel) { padding = new RectOffset(24, 22, 0, 0) };
            Input.normal.background = Tex(T.Bg2);
            Input.hover.background = Tex(T.Bg3);
            Input.focused.background = Tex(T.Bg0);
            Input.hover.textColor = Input.focused.textColor = T.Text;
            Placeholder = new GUIStyle(Input) { fontStyle = FontStyle.Italic, normal = { background = null, textColor = T.Text3 } };
            Placeholder.hover.background = null;

            // Fields that sit on a raised bar (Bg2) need the darker surface to show as fields.
            Field = new GUIStyle(Input) { padding = new RectOffset(8, 8, 0, 0) };
            Field.normal.background = Tex(T.Bg0);
            Field.hover.background = Tex(T.Bg0);
            Field.focused.background = Tex(T.Bg0);
            FieldPlaceholder = new GUIStyle(Placeholder) { padding = new RectOffset(8, 8, 0, 0) };

            Edit = new GUIStyle(baseLabel) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(6, 6, 0, 0) };
            Edit.normal.background = Edit.focused.background = Edit.hover.background = Tex(T.Bg0);
            Edit.focused.textColor = Edit.hover.textColor = T.Text;

            Ghost = new GUIStyle(GUIStyle.none);
            Ghost.normal.background = Tex(T.Bg2);
            Ghost.hover.background = Tex(T.Bg3);
            Ghost.active.background = Tex(T.Line);
            GhostText = new GUIStyle(baseLabel) { padding = new RectOffset(0, 0, 0, 0), normal = { textColor = T.Text } };
            Active = new GUIStyle(GUIStyle.none);
            Active.normal.background = Active.hover.background = Tex(T.Accent);
            ActiveText = new GUIStyle(GhostText) { fontStyle = FontStyle.Bold, normal = { textColor = T.ProText } };
            Accent = new GUIStyle(GUIStyle.none);
            Accent.normal.background = Tex(T.Accent);
            Accent.hover.background = Tex(T.AccentHover);
            AccentText = new GUIStyle(ActiveText) { alignment = TextAnchor.MiddleCenter };
            AccentTextDim = new GUIStyle(AccentText) { fontStyle = FontStyle.Normal, normal = { textColor = T.Text } };
            IconButton = new GUIStyle(GUIStyle.none);
            IconButton.hover.background = Tex(T.Bg3);

            ProPill = new GUIStyle(baseLabel)
            {
                fontSize = 9, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(0, 0, 0, 0),
                normal = { background = Tex(T.Pro), textColor = T.ProText }
            };
            Count = new GUIStyle(baseLabel) { fontSize = 11, alignment = TextAnchor.MiddleRight, normal = { textColor = T.Text3 } };
            Warn = new GUIStyle(Count) { normal = { textColor = T.Changed } };
            Sub = new GUIStyle(Count) { alignment = TextAnchor.MiddleLeft, padding = new RectOffset(0, 0, 0, 0) };
            WarnLeft = new GUIStyle(Sub) { normal = { textColor = T.Changed } };
            Hint = new GUIStyle(baseLabel) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Italic, normal = { textColor = T.Text3 } };
            BarLabel = new GUIStyle(baseLabel) { fontStyle = FontStyle.Bold, padding = new RectOffset(0, 0, 0, 0) };
            Title = new GUIStyle(baseLabel) { fontSize = 14, fontStyle = FontStyle.Bold, padding = new RectOffset(0, 0, 0, 0) };
            Body = new GUIStyle(baseLabel) { wordWrap = true, alignment = TextAnchor.UpperLeft, padding = new RectOffset(0, 0, 0, 0), normal = { textColor = T.Text2 } };
        }
    }
}
