using System;
using System.Collections.Generic;
using System.Text;
using Bemo.Win32;

namespace Bemo
{
    public sealed class HotKeyConstants
    {
        public const int HOTKEYF_SHIFT           = 0x01;
        public const int HOTKEYF_CONTROL         = 0x02;
        public const int HOTKEYF_ALT             = 0x04;
        public const int HOTKEYF_EXT             = 0x08;
        public const int MOD_ALT                 = 0x0001;
        public const int MOD_CONTROL             = 0x0002;
        public const int MOD_SHIFT               = 0x0004;
        public const int MOD_WIN                 = 0x0008;
        public const int MOD_NOREPEAT = 0x4000;
        public const int  HKCOMB_NONE            = 0x0001;
        public const int HKCOMB_S                = 0x0002;
        public const int HKCOMB_C                = 0x0004;
        public const int HKCOMB_A                = 0x0008;
        public const int HKCOMB_SC               = 0x0010;
        public const int HKCOMB_SA               = 0x0020;
        public const int  HKCOMB_CA              = 0x0040;
        public const int  HKCOMB_SCA             = 0x0080;
        public const int HKM_SETHOTKEY           = (WindowMessages.WM_USER+1);
        public const int HKM_GETHOTKEY = (WindowMessages.WM_USER + 2);
        public const int HKM_SETRULES = (WindowMessages.WM_USER + 3);
    }
}

namespace Bemo.Win32
{
    public class HotKeyShortcut
    {
        public bool IsCtrlModifier
        {
            get { return isCtrlModifier; }
            set { isCtrlModifier = value; }
        }
        public bool IsAltModifier
        {
            get { return isAltModifier; }
            set { isAltModifier = value; }
        }
        public bool IsShiftModifier
        {
            get { return isShiftModifier; }
            set { isShiftModifier = value; }
        }
        public char VirtualKey
        {
            get { return virtualKey; }
            set { virtualKey = value; }
        }
        public short HotKeyControlCode
        {
            get
            {
                int mod = 0;
                mod |= IsCtrlModifier ? HotKeyConstants.HOTKEYF_CONTROL : 0;
                mod |= IsAltModifier ? HotKeyConstants.HOTKEYF_ALT : 0;
                mod |= IsShiftModifier ? HotKeyConstants.HOTKEYF_SHIFT : 0;
                mod |= isExtendedVk ? HotKeyConstants.HOTKEYF_EXT : 0;
                return WinDefApi.MAKEWORD((int)VirtualKey, mod);
            }
            set
            {
                int mod = WinDefApi.HIBYTE(value);
                IsCtrlModifier = (mod & HotKeyConstants.HOTKEYF_CONTROL) != 0;
                IsAltModifier = (mod & HotKeyConstants.HOTKEYF_ALT) != 0;
                IsShiftModifier = (mod & HotKeyConstants.HOTKEYF_SHIFT) != 0;
                isExtendedVk = (mod & HotKeyConstants.HOTKEYF_EXT) != 0;
                VirtualKey = (char)WinDefApi.LOBYTE(value);
            }
        }
        public int RegisterHotKeyModifierFlags
        {
            get
            {
                int mod = 0;
                mod |= IsCtrlModifier ? HotKeyConstants.MOD_CONTROL : 0;
                mod |= IsAltModifier ? HotKeyConstants.MOD_ALT : 0;
                mod |= IsShiftModifier ? HotKeyConstants.MOD_SHIFT : 0;
                return mod;
            }
            set
            {
                IsCtrlModifier = (value & HotKeyConstants.MOD_CONTROL) != 0;
                IsAltModifier = (value & HotKeyConstants.MOD_ALT) != 0;
                IsShiftModifier = (value & HotKeyConstants.MOD_SHIFT) != 0;
            }
        }
        public int RegisterHotKeyVirtualKeyCode
        {
            get
            {
                return (int)VirtualKey;
            }
            set
            {
                VirtualKey = (char)value;
            }
        }
        bool isCtrlModifier;
        bool isAltModifier;
        bool isShiftModifier;
        bool isExtendedVk;
        char virtualKey;
    }
}
