#region license
// This file is part of Vocaluxe.
// 
// Vocaluxe is free software: you can redistribute it and/or modify
// it under the terms of the GNU General Public License as published by
// the Free Software Foundation, either version 3 of the License, or
// (at your option) any later version.
// 
// Vocaluxe is distributed in the hope that it will be useful,
// but WITHOUT ANY WARRANTY; without even the implied warranty of
// MERCHANTABILITY or FITNESS FOR A PARTICULAR PURPOSE.  See the
// GNU General Public License for more details.
// 
// You should have received a copy of the GNU General Public License
// along with Vocaluxe. If not, see <http://www.gnu.org/licenses/>.
#endregion

using System;
using System.Collections.Generic;
using System.Linq;
using Vocaluxe.Base;
using Vocaluxe.Lib.Sound.Record;
using VocaluxeLib;
using VocaluxeLib.Menu;

namespace Vocaluxe.Screens
{
    public class CScreenOptionsRecord : CScreenOptionsBase
    {
        // Version number for theme files. Increment it, if you've changed something on the theme files!
        protected override int _ScreenVersion
        {
            get { return 6; }
        }

        protected override EScreen _OptionsScreen
        {
            get { return EScreen.OptionsRecord; }
        }

        private const string _SelectSlideRecordDevices = "SelectSlideRecordDevices";

        private readonly string[] _SelectSlideRecordPlayer =
        {
            "SelectSlideRecordPlayer1", "SelectSlideRecordPlayer2", "SelectSlideRecordPlayer3", "SelectSlideRecordPlayer4", "SelectSlideRecordPlayer5", "SelectSlideRecordPlayer6"
        };

        private const string _SelectSlideDelay = "SelectSlideDelay";

        private const string _StaticWarning = "StaticWarning";
        private const string _TextWarning = "TextWarning";

        private const string _ButtonExit = "ButtonExit";
        private const string _ButtonDelayTest = "ButtonDelayTest";

        private readonly string[] _TextPlayer = { "TextPlayer1", "TextPlayer2", "TextPlayer3", "TextPlayer4", "TextPlayer5", "TextPlayer6" };

        private readonly string[] _TextDelayPlayer = { "TextDelayPlayer1", "TextDelayPlayer2", "TextDelayPlayer3", "TextDelayPlayer4", "TextDelayPlayer5", "TextDelayPlayer6" };

        private readonly string[] _EqualizerPlayer = { "EqualizerPlayer1", "EqualizerPlayer2", "EqualizerPlayer3", "EqualizerPlayer4", "EqualizerPlayer5", "EqualizerPlayer6" };

        private readonly string[] _StaticEnergyPlayer = new string[]
            { "StaticEnergyPlayer1", "StaticEnergyPlayer2", "StaticEnergyPlayer3", "StaticEnergyPlayer4", "StaticEnergyPlayer5", "StaticEnergyPlayer6" };
        private float[] _ChannelEnergy;

        private IReadOnlyList<CRecordDevice> _Devices;
        private List<SMicConfig> _MissingDevices;
        private bool _Connected => _DeviceNr >= 0 && _DeviceNr < _Devices.Count;
        private int _DeviceNr;

        private readonly CDelayTest _DelayTest = new CDelayTest(6);

        public override EMusicType CurrentMusicType
        {
            get { return EMusicType.Game; }
        }

        private int _WarningStream = -1;
        private bool _HasPlayedWarningSound = false;

        private static int PlaySound(ESounds sound, int volume)
        {
            var streamId = CSound.PlaySound(sound, false);
            CSound.SetStreamVolume(streamId, volume);

            return streamId;
        }

        public override void Init()
        {
            base.Init();

            var values = new List<string> { _StaticWarning };
            values.AddRange(_StaticEnergyPlayer);
            _ThemeStatics = values.ToArray();

            _ThemeTexts = new string[]
            {
                _TextWarning, _TextPlayer[0], _TextPlayer[1], _TextPlayer[2], _TextPlayer[3], _TextPlayer[4], _TextPlayer[5], _TextDelayPlayer[0], _TextDelayPlayer[1],
                _TextDelayPlayer[2], _TextDelayPlayer[3], _TextDelayPlayer[4], _TextDelayPlayer[5]
            };
            _ThemeButtons = new string[] { _ButtonExit, _ButtonDelayTest };
            _ThemeSelectSlides = new string[]
            {
                _SelectSlideRecordDevices, _SelectSlideRecordPlayer[0], _SelectSlideRecordPlayer[1], _SelectSlideRecordPlayer[2], _SelectSlideRecordPlayer[3],
                _SelectSlideRecordPlayer[4], _SelectSlideRecordPlayer[5], _SelectSlideDelay
            };
            _ThemeEqualizers = new string[] { _EqualizerPlayer[0], _EqualizerPlayer[1], _EqualizerPlayer[2], _EqualizerPlayer[3], _EqualizerPlayer[4], _EqualizerPlayer[5] };
        }

        public override void LoadTheme(string xmlPath)
        {
            base.LoadTheme(xmlPath);

            for (var i = 0; i < 26; i++)
            {
                _SelectSlides[_SelectSlideDelay].AddValue(i * 20 + " ms");
            }

            _ChannelEnergy = new float[_StaticEnergyPlayer.Length];

            for (var i = 0; i < _ChannelEnergy.Length; i++)
            {
                _Statics[_StaticEnergyPlayer[i]].Visible = false;
                _ChannelEnergy[i] = 0f;
            }
        }

        public override bool HandleInput(SKeyEvent keyEvent)
        {
            if (_HandleNavigationInput(keyEvent))
            {
                return true;
            }

            base.HandleInput(keyEvent);

            if (keyEvent.KeyPressed) { }
            else
            {
                switch (keyEvent.Key)
                {
                    case Keys.Escape:
                    case Keys.Back:
                        CGraphics.FadeTo(EScreen.Main);
                        _LeaveScreen();
                        break;

                    case Keys.S:
                        CParty.SetNormalGameMode();
                        CGraphics.FadeTo(EScreen.Song);
                        _LeaveScreen();
                        break;

                    case Keys.Enter:
                        if (_Buttons[_ButtonExit].Selected)
                        {
                            CGraphics.FadeTo(EScreen.Main);
                            _LeaveScreen();
                        }

                        if (_Buttons[_ButtonDelayTest].Selected)
                        {
                            _TestDelay();
                        }

                        break;

                    case Keys.D:
                        _TestDelay();
                        break;

                    case Keys.Left:
                        _SelectSlideAction();
                        break;

                    case Keys.Right:
                        _SelectSlideAction();
                        break;
                }
            }

            return true;
        }

        public override bool HandleMouse(SMouseEvent mouseEvent)
        {
            if (_HandleNavigationMouse(mouseEvent))
            {
                return true;
            }

            base.HandleMouse(mouseEvent);

            if (mouseEvent.RB)
            {
                CGraphics.FadeTo(EScreen.Main);
                _LeaveScreen();
            }

            if (mouseEvent.LB && _IsMouseOverCurSelection(mouseEvent))
            {
                _SelectSlideAction();

                if (_Buttons[_ButtonExit].Selected)
                {
                    CGraphics.FadeTo(EScreen.Main);
                    _LeaveScreen();
                }

                if (_Buttons[_ButtonDelayTest].Selected)
                {
                    _TestDelay();
                }
            }

            return true;
        }

        public override bool UpdateGame()
        {
            for (var i = 0; i < CSettings.MaxNumPlayer; i++)
            {
                CRecord.AnalyzeBuffer(i);
            }

            if (_DelayTest.Running)
            {
                _DelayTest.Update();
                for (var p = 0; p < CSettings.MaxNumPlayer; ++p)
                {
                    _Texts[_TextDelayPlayer[p]].Text = _DelayTest.Delays[p] == 0 ? "??? ms" : _DelayTest.Delays[p].ToString("000") + " ms";
                }
            }

            if (_CheckMicConfig())
            {
                for (var p = 0; p < CSettings.MaxNumPlayer; ++p)
                {
                    if (_SelectSlides[_SelectSlideRecordPlayer[p]].Selection > 0)
                    {
                        _ChannelEnergy[p] = CRecord.GetMaxVolume(p);
                        _Equalizers[_EqualizerPlayer[p]].Update(CRecord.ToneWeigth(p), CRecord.GetMaxVolume(p));
                    }
                    else
                    {
                        _ChannelEnergy[p] = 0f;
                        _Equalizers[_EqualizerPlayer[p]].Reset();
                    }
                }
            }
            else
            {
                for (var i = 0; i < _ChannelEnergy.Length; i++)
                {
                    _ChannelEnergy[i] = 0f;
                }

                for (var p = 0; p < CSettings.MaxNumPlayer; ++p)
                {
                    _Equalizers[_EqualizerPlayer[p]].Reset();
                }
            }

            var warning = _GetWarning();
            var showWarning = warning != null;
            _Statics[_StaticWarning].Visible = showWarning;
            _Texts[_TextWarning].Visible = showWarning;
            if (showWarning)
            {
                _Texts[_TextWarning].Text = warning;
            }
            else
            {
                _HasPlayedWarningSound = false;
            }

            if (_Texts[_TextWarning].Visible && !_HasPlayedWarningSound)
            {
                _WarningStream = CScreenOptionsRecord.PlaySound(ESounds.Warning, CConfig.SoundEffectVolume);
                _HasPlayedWarningSound = true;
            }

            return true;
        }

        public override void OnShow()
        {
            base.OnShow();

            for (var i = 0; i < _ChannelEnergy.Length; i++)
            {
                _ChannelEnergy[i] = 0f;
            }

            _Devices = CRecord.GetDevices();
            _UpdateDevices(selectFirstPlayer: true);
            _UpdateChannels();
            if (_Devices.Count > 0)
            {
                CRecord.Start();
            }

            _Statics[_StaticWarning].Visible = false;
            _Texts[_TextWarning].Visible = false;
            _HasPlayedWarningSound = false;

            _DelayTest.Reset();

            _SelectSlides[_SelectSlideDelay].Selection = CConfig.Config.Record.MicDelay / 20;
        }

        public override void OnShowFinish()
        {
            base.OnShowFinish();
        }

        public override void Draw()
        {
            base.Draw();

            for (var i = 0; i < _StaticEnergyPlayer.Length; i++)
            {
                if (_ChannelEnergy[i] > 0f)
                {
                    var rect = new SRectF(_Statics[_StaticEnergyPlayer[i]].Rect.X,
                        _Statics[_StaticEnergyPlayer[i]].Rect.Y,
                        _Statics[_StaticEnergyPlayer[i]].Rect.W * _ChannelEnergy[i],
                        _Statics[_StaticEnergyPlayer[i]].Rect.H,
                        _Statics[_StaticEnergyPlayer[i]].Rect.Z);

                    CDraw.DrawTexture(_Statics[_StaticEnergyPlayer[i]].Texture, _Statics[_StaticEnergyPlayer[i]].Rect,
                        new SColorF(1f, 1f, 1f, 1f), rect);
                }
            }
        }

        public override void OnClose()
        {
            base.OnClose();
            CRecord.Stop();
            // Discard any unresolved conflicts in the live preview.
            CMicAssignments.Restore(_Devices, CConfig.Config.Record.MicConfig);
            _DelayTest.Reset();
        }

        private void _OnDeviceEvent()
        {
            if (_SelectSlides[_SelectSlideRecordDevices].Selection != _DeviceNr)
            {
                _DeviceNr = _SelectSlides[_SelectSlideRecordDevices].Selection;
                _UpdateChannels();
            }
        }

        private void _SaveDelayConfig()
        {
            var delay = _SelectSlides[_SelectSlideDelay].Selection * 20;
            if (CConfig.Config.Record.MicDelay != delay)
            {
                CConfig.Config.Record.MicDelay = delay;
                CConfig.SaveConfig();
            }
        }

        private void _UpdateDevices(bool selectFirstPlayer = false)
        {
            var slide = _SelectSlides[_SelectSlideRecordDevices];
            slide.Clear();
            if (selectFirstPlayer)
            {
                _DeviceNr = 0;
            }

            for (var i = 0; i < _Devices.Count; i++)
            {
                slide.AddValue(_Devices[i].Name);
                if (selectFirstPlayer && _Devices[i].PlayerChannel.Contains(1))
                {
                    _DeviceNr = i;
                }
            }

            // Offline entries are for display only. Never pass them to the recording backend.
            var saved = CConfig.Config.Record.MicConfig;
            _MissingDevices = CMicAssignments.Missing(_Devices, saved);
            for (var i = 0; i < _MissingDevices.Count; i++)
            {
                var mic = _MissingDevices[i];
                slide.AddValue(CLanguage.Translate("TR_SCREENORECORD_DISCONNECTED") + " – " + mic.DeviceName);
                if (selectFirstPlayer && saved[0].Channel > 0 && mic.DeviceKey == saved[0].DeviceKey)
                {
                    _DeviceNr = _Devices.Count + i;
                }
            }

            if (_Devices.Count + _MissingDevices.Count == 0)
            {
                _DeviceNr = -1;
                return;
            }

            slide.Selection = _DeviceNr;
        }

        private void _ApplyChannelEdit()
        {
            if (!_Connected || _HasChannelConflict())
            {
                return;
            }

            var device = _Devices[_DeviceNr];
            var players = new int[device.Channels];
            for (var p = 0; p < CSettings.MaxNumPlayer; ++p)
            {
                var channel = _SelectSlides[_SelectSlideRecordPlayer[p]].Selection;
                if (channel > 0)
                {
                    players[channel - 1] = p + 1;
                }
            }

            if (device.PlayerChannel.SequenceEqual(players))
            {
                return;
            }

            CRecord.Stop();
            device.PlayerChannel = players;
            if (!_CheckMicConfig())
            {
                // Wait for the duplicate player assignment to be resolved before opening both inputs.
                return;
            }

            if (CMicAssignments.SaveChanges(_Devices, ref CConfig.Config.Record))
            {
                CConfig.SaveConfig();
                _UpdateDevices();
            }

            CRecord.Start();
        }

        private void _SelectSlideAction()
        {
            if (_SelectSlides[_SelectSlideRecordDevices].Selected)
            {
                _OnDeviceEvent();
            }

            for (var i = 0; i < _SelectSlideRecordPlayer.Length; ++i)
            {
                if (_SelectSlides[_SelectSlideRecordPlayer[i]].Selected)
                {
                    _ApplyChannelEdit();
                }
            }

            if (_SelectSlides[_SelectSlideDelay].Selected)
            {
                _SaveDelayConfig();
            }
        }

        private void _UpdateChannels()
        {
            for (var p = 0; p < CSettings.MaxNumPlayer; ++p)
            {
                var slide = _SelectSlides[_SelectSlideRecordPlayer[p]];
                slide.Clear();
                slide.Visible = _DeviceNr >= 0;
                slide.Enabled = _Connected;
                var off = CLanguage.Translate("TR_CONFIG_OFF");
                if (_Connected)
                {
                    var device = _Devices[_DeviceNr];
                    slide.NumVisible = device.Channels + 1;
                    slide.AddValue(off);
                    for (var channel = 1; channel <= device.Channels; channel++)
                    {
                        slide.AddValue(channel.ToString());
                    }

                    slide.Selection = Array.IndexOf(device.PlayerChannel, p + 1) + 1;
                }
                else if (_DeviceNr >= 0)
                {
                    var missing = _MissingDevices[_DeviceNr - _Devices.Count];
                    var saved = CConfig.Config.Record.MicConfig[p];
                    slide.NumVisible = 1;
                    slide.AddValue(saved.Channel > 0 && saved.DeviceKey == missing.DeviceKey
                                       ? saved.Channel.ToString() : off);
                }
            }
        }

        private bool _CheckMicConfig()
        {
            var isSet = new bool[CSettings.MaxNumPlayer];

            foreach (var device in _Devices)
            {
                for (var i = 0; i < device.Channels; ++i)
                {
                    if (device.PlayerChannel[i] > 0)
                    {
                        if (isSet[device.PlayerChannel[i] - 1])
                        {
                            return false;
                        }

                        isSet[device.PlayerChannel[i] - 1] = true;
                    }
                }
            }

            return true;
        }

        private string _GetWarning()
        {
            if (_DeviceNr < 0)
            {
                return "TR_SCREENORECORD_NO_MIC_WARNING";
            }

            if (!_CheckMicConfig())
            {
                return "TR_SCREENORECORD_MIC_WARNING";
            }

            return _HasChannelConflict() ? "TR_SCREENORECORD_CHANNEL_WARNING" : null;
        }

        private bool _HasChannelConflict()
        {
            var usedChannels = new HashSet<int>();
            foreach (var selectSlide in _SelectSlideRecordPlayer)
            {
                var channel = _SelectSlides[selectSlide].Selection;
                if (channel > 0 && !usedChannels.Add(channel))
                {
                    return true;
                }
            }

            return false;
        }

        private void _TestDelay()
        {
            _DelayTest.Reset();
            _DelayTest.Start(new int[] { 0, 1, 2, 3, 4, 5 });
        }

        private void _LeaveScreen()
        {
            if (_WarningStream != -1)
            {
                CSound.Close(_WarningStream);
                _WarningStream = -1;
            }
        }

        protected override void _SaveOptions()
        {
            _LeaveScreen();
        }
    }
}
