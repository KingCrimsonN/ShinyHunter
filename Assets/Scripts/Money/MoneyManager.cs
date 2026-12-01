using System;
using UnityEngine;

public class MoneyManager : MonoBehaviour, ISaveable
{
    [SerializeField] private int startingMoney = 0;
    private int currentMoney;

    public static MoneyManager Instance { get; private set; }

    public event Action OnMoneyChanged;

    [SerializeField] private AudioClip moneySound;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        currentMoney = startingMoney;
        SaveManager.Register(this);
    }

    private void OnDestroy()
    {
        if (Instance == this) SaveManager.Unregister(this);
    }

    public string SaveKey => "Money";

    public void Save(SaveSection section) => section.Write("amount", currentMoney);

    public void Load(SaveSection section)
    {
        currentMoney = Mathf.Max(0, section.Read("amount", startingMoney));
        OnMoneyChanged?.Invoke();
    }

    public int GetCurrentMoney()
    {
        return currentMoney;
    }

    public void AddMoney(int amount)
    {
        if (amount <= 0) return;
        currentMoney += amount;
        OnMoneyChanged?.Invoke();
        PlayMoneySound();
    }

    public bool TrySpendMoney(int amount)
    {
        if (currentMoney >= amount)
        {
            currentMoney -= amount;
            OnMoneyChanged?.Invoke();
            PlayMoneySound();
            return true;
        }
        return false;
    }

    public void PlayMoneySound()
    {
        if (moneySound != null)
        {
            SoundFXManager.instance.PlaySoundFX(moneySound, transform, 1f);
        }
    }
}
