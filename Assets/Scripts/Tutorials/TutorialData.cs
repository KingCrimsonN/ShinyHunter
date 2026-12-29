using System;
using UnityEngine;

/// <summary>The parts of the game with a tutorial. Saved by NAME (TutorialManager), so don't rename them; new ones can go anywhere.</summary>
public enum TutorialTopic { Inventory, CritterDex, Cooking, Processing, Shop, Capturing }

/// <summary>One tutorial: a title and its pages (a picture and a text each). Assigned to TutorialManager's list.</summary>
[CreateAssetMenu(fileName = "NewTutorial", menuName = "ShinyHunt/Tutorial")]
public class TutorialData : ScriptableObject
{
    [Serializable]
    public class Page
    {
        [Tooltip("Optional: a screenshot or drawing.")]
        public Sprite image;
        [TextArea(4, 12)] public string text;
    }

    [Tooltip("Which part of the game it is for.")]
    public TutorialTopic topic;
    [SerializeField] private string title;
    [SerializeField] private Page[] pages = new Page[1];

    [SerializeField, HideInInspector] private TextLinks textLinks = new TextLinks();

    public int PageCount => pages.Length;

    /// <summary>The texts in the current language.</summary>
    public string DisplayTitle => textLinks.Get(title);
    public string GetText(int page) => textLinks.Get(pages[page].text);
    public Sprite GetImage(int page) => pages[page].image;
}
