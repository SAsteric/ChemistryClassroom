using UnityEngine;
using UnityEngine.UI;
using static Unity.VisualScripting.Member;

/// <summary>
/// Trung tâm âm thanh - các slot clip khớp 1:1 với thư mục trong Assets/Audio/
/// (xem Assets/Audio/README.md). Mọi hàm phát đều no-op an toàn khi slot còn trống,
/// nên game chạy bình thường trước khi import bất kỳ clip nào.
/// </summary>
public class AudioManager : MonoBehaviour
{
    [Header("Audio Sources")]
    [SerializeField] private AudioSource SFXAudioSource;
    [SerializeField] private AudioSource MusicAudioSource;
    [Tooltip("Nguồn riêng cho các loop điều kiện (KHUẤY / NHIỆT / ĐIỆN). Tự tạo runtime nếu để trống.")]
    [SerializeField] private AudioSource HeatloopSource;
    [SerializeField] private AudioSource ElecloopSource;

    [Header("Audio Clips")]
    [SerializeField] private AudioClip completeMixClip;
    [SerializeField] private AudioClip putLiquidInClip;
    [SerializeField] private AudioClip burnSoundClip;
    [SerializeField] private AudioClip takeBottleClip;
    [SerializeField] private AudioClip placeItemClip;
    [SerializeField] private AudioClip newItemFoundClip;
    [SerializeField] private AudioClip btnClick;
    [SerializeField] private AudioClip pourClip;
    [Header("Audio Clips - Lab Loops (Assets/Audio/SFX/Stir, Heat, Electrolysis)")]
    [SerializeField] private AudioClip stirLoop;
    [SerializeField] private AudioClip heatLoop;
    [SerializeField] private AudioClip electrolysisLoop;
    [Tooltip("Volume riêng của loop, nhân với SFX volume chung.")]
    [SerializeField, Range(0f, 1f)] private float loopVolumeScale = 0.8f;

    [Header("Audio Clips - Reaction Families (Assets/Audio/SFX/Reactions)")]
    [SerializeField] private AudioClip gasClip;         // Gas/         - xì, bọt khí
    [SerializeField] private AudioClip combustionClip;  // Combustion/  - cháy
    [SerializeField] private AudioClip burstClip;       // Burst/       - nổ nhẹ
    [SerializeField] private AudioClip thermalClip;     // Thermal/     - nung, khử
    [SerializeField] private AudioClip precipitateClip; // Precipitate/ - kết tủa
    [SerializeField] private AudioClip neutralizeClip;  // Neutralize/  - trung hòa

    [Header("UI Controls (Optional)")]
    [SerializeField] private Slider SFX;
    [SerializeField] private Slider Music;

    public static float sfxVolume = 1f;
    public static float musicVolume = 1f;
    public static bool SFXIsEnable = true;
    public static bool MusicIsEnable = true;

    private float tempMusicVol;
    private float tempSfxVol;
    private bool tempMusicEnable;
    private bool tempSfxEnable;

    // Pitch ngẫu nhiên cho mỗi lần phát: cùng một họ sound không nghe giống hệt nhau
    // (mỗi one-shot "chốt" pitch lúc phát, không ảnh hưởng các shot đang chạy).
    private const float PitchMin = 0.92f;
    private const float PitchMax = 1.08f;

    private void Start()
    {
        ReadStoredVolumes();
        RefreshVolumeControls();
    }

    private static void ReadStoredVolumes()
    {
        musicVolume = Mathf.Clamp01(PlayerPrefs.GetFloat("MusicVolume", 1f));
        sfxVolume = Mathf.Clamp01(PlayerPrefs.GetFloat("SFXVolume", 1f));
        MusicIsEnable = PlayerPrefs.GetInt("MusicEnable", 1) == 1;
        SFXIsEnable = PlayerPrefs.GetInt("SFXEnable", 1) == 1;
    }

    private void RefreshVolumeControls()
    {
        // The original title screen sliders still use normalized 0-1 values.
        // Don't invoke their preview callbacks while syncing saved preferences.
        if (Music != null) Music.SetValueWithoutNotify(musicVolume);
        if (SFX != null) SFX.SetValueWithoutNotify(sfxVolume);
        tempMusicVol = musicVolume;
        tempSfxVol = sfxVolume;
        tempMusicEnable = MusicIsEnable;
        tempSfxEnable = SFXIsEnable;
        ApplyVolumeToSources();
    }

    // Runtime pause settings share the title menu's PlayerPrefs keys. All
    // methods are safe even if the scene's audio sources/clips are not wired.
    public static float GetMusicVolume()
    {
        return PlayerPrefs.GetInt("MusicEnable", 1) == 1
            ? Mathf.Clamp01(PlayerPrefs.GetFloat("MusicVolume", 1f)) : 0f;
    }

    public static float GetSfxVolume()
    {
        return PlayerPrefs.GetInt("SFXEnable", 1) == 1
            ? Mathf.Clamp01(PlayerPrefs.GetFloat("SFXVolume", 1f)) : 0f;
    }

    public static void SetMusicVolume(float volume)
    {
        SetStoredVolume("MusicVolume", "MusicEnable", volume);
    }

    public static void SetSfxVolume(float volume)
    {
        SetStoredVolume("SFXVolume", "SFXEnable", volume);
    }

    private static void SetStoredVolume(string volumeKey, string enabledKey, float volume)
    {
        PlayerPrefs.SetFloat(volumeKey, Mathf.Clamp01(volume));
        // Zero volume is silent without disabling playback: a lab loop can
        // start at zero and become audible when the player raises the volume.
        // Moving the slider also clears any legacy title-menu mute toggle.
        PlayerPrefs.SetInt(enabledKey, 1);
        ReadStoredVolumes();
        foreach (AudioManager manager in FindObjectsByType<AudioManager>(FindObjectsInactive.Include))
            if (manager != null) manager.RefreshVolumeControls();
    }
    public void OnSliderChanged()
    {
        if (Music != null) tempMusicVol = Music.value;
        if (SFX != null) tempSfxVol = SFX.value;

        if (MusicAudioSource != null) MusicAudioSource.volume = tempMusicVol;
        if (SFXAudioSource != null) SFXAudioSource.volume = tempSfxVol;
    }
    public void MusicOn() { tempMusicEnable = true; }
    public void MusicOff() { tempMusicEnable = false; }
    public void SFXOn() { tempSfxEnable = true; }
    public void SFXOff() { tempSfxEnable = false; }
    public void ApplySettings()
    {
        musicVolume = tempMusicVol;
        sfxVolume = tempSfxVol;
        MusicIsEnable = tempMusicEnable;
        SFXIsEnable = tempSfxEnable;

        PlayerPrefs.SetFloat("MusicVolume", musicVolume);
        PlayerPrefs.SetFloat("SFXVolume", sfxVolume);
        PlayerPrefs.SetInt("MusicEnable", MusicIsEnable ? 1 : 0);
        PlayerPrefs.SetInt("SFXEnable", SFXIsEnable ? 1 : 0);
        PlayerPrefs.Save();
        ApplyVolumeToSources();
    }
    private void ApplyVolumeToSources()
    {
        if (SFXAudioSource != null)
        {
            SFXAudioSource.mute = !SFXIsEnable;
            SFXAudioSource.volume = sfxVolume;
        }
        if (MusicAudioSource != null)
        {
            MusicAudioSource.mute = !MusicIsEnable;
            MusicAudioSource.volume = musicVolume;
        }
        if (HeatloopSource != null)
        {
            HeatloopSource.mute = !SFXIsEnable;
            HeatloopSource.volume = sfxVolume * loopVolumeScale;
        }
        if (ElecloopSource != null)
        {
            ElecloopSource.mute = !SFXIsEnable;
            ElecloopSource.volume = sfxVolume * loopVolumeScale;
        }
    }

    // ---- One-shots (các slot gốc) ----

    public void PlayLiqidSound()
    {
        PlayOneShotRandomPitch(putLiquidInClip, 1);
    }
    public void PlaceItemSound()
    {
        PlayOneShotRandomPitch(placeItemClip, 1);
    }
    public void TakeBottleSound()
    {
        PlayOneShotRandomPitch(takeBottleClip, 1);
    }
    public void BurnSound()
    {
        PlayOneShotRandomPitch(burnSoundClip, 1);
    }
    public void PlayMixSound()
    {
        PlayOneShotRandomPitch(completeMixClip, 1);
    }
    public void NewItemFound()
    {
        PlayOneShotRandomPitch(newItemFoundClip, 1);
    }
    public void ButtonClick()
    {
        PlayOneShotRandomPitch(btnClick, 0.3f);
    }
    public void PourClip()
    {
        PlayOneShotRandomPitch(pourClip, 1);
    }

    // ---- Họ phản ứng (Assets/Audio/SFX/Reactions - bảng §4 trong README) ----

    /// <summary>Họ Gas - xì / bọt khí.</summary>
    public void PlayReactionGas() { PlayLoop(SFXAudioSource, gasClip, sfxVolume); }
    /// <summary>Họ Combustion - cháy; nếu trống thì dùng burnSoundClip.</summary>
    public void PlayReactionCombustion() { PlayOneShotRandomPitch(combustionClip != null ? combustionClip : burnSoundClip,1); }
    /// <summary>Họ Burst - nổ nhẹ (Na, K + nước), nhỏ hơn chút.</summary>
    public void PlayReactionBurst() { PlayOneShotRandomPitch(burstClip,1); }
    /// <summary>Họ Thermal - nung / khử dưới đèn.</summary>
    public void PlayReactionThermal() { PlayOneShotRandomPitch(thermalClip, 1); }
    /// <summary>Họ Precipitate - kết tủa.</summary>
    public void PlayReactionPrecipitate() { PlayOneShotRandomPitch(precipitateClip, 1); }
    /// <summary>Họ Neutralize - trung hòa, dịu hơn ~30%.</summary>
    public void PlayReactionNeutralize() { PlayOneShotRandomPitch(neutralizeClip, 1); }

    // ---- Loop điều kiện (KHUẤY / NHIỆT / ĐIỆN) ----

    /// <summary>Bật loop KHUẤY - gọi khi bật điều kiện khuấy.</summary>
    public void PlayStirLoop() { SFXAudioSource.PlayOneShot(stirLoop); }
    /// <summary>Bật loop NHIỆT - gọi khi bật đèn đun.</summary>
    public void PlayHeatLoop() { PlayLoop(HeatloopSource,heatLoop,1); }
    /// <summary>Bật loop ĐIỆN - gọi khi bật điện phân.</summary>
    public void PlayElectrolysisLoop() { PlayLoop(ElecloopSource,electrolysisLoop,0.5f); }
    /// <summary>Tắt mọi loop điều kiện đang chạy.</summary>
    public void StopLabLoop()
    {
        if (ElecloopSource != null) ElecloopSource.Stop();
    }
    public void StopHeatLoop()
    {
        if (HeatloopSource != null)
        {
            HeatloopSource.clip = heatLoop;
            HeatloopSource.Stop();
        }
    }
    public void StopGas()
    {
        if (SFXAudioSource != null)
        {
            SFXAudioSource.clip = gasClip;
            SFXAudioSource.Stop();
        }
    }
    public void StopElectrolysisLoop()
    {
        if (ElecloopSource != null)
        {
            ElecloopSource.clip = electrolysisLoop;
            ElecloopSource.Stop();
        }
    }

    public void PlayMusic()
    {
        if (MusicAudioSource == null) return;
        MusicAudioSource.Play();
    }

    // ---- Helpers ----

    private void PlayOneShotRandomPitch(AudioClip clip, float sound)
    {
        if (!SFXIsEnable || clip == null || SFXAudioSource == null) return;
        SFXAudioSource.pitch = Random.Range(PitchMin, PitchMax);
        SFXAudioSource.PlayOneShot(clip, sound);
    }

    private void PlayLoop(AudioSource source ,AudioClip clip, float volume)
    {
        if (!SFXIsEnable || clip == null) return;
        EnsureLoopSource(source);
        if (source.clip == clip && source.isPlaying) return; // clip này đang chạy rồi
        source.clip = clip;
        source.loop = true;
        source.mute = !SFXIsEnable;
        source.volume = volume;
        source.Play();
    }

    private void EnsureLoopSource(AudioSource source)
    {
        if (source != null) return;
        source = gameObject.AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = 0f; // 2D - âm lab / UI
    }
}
