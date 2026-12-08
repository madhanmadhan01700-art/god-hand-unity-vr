using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public enum CreationPieceKind
{
    Mountain,
    Water,
    Forest
}

/// <summary>Owns the simple Level 1 creation objective and return navigation.</summary>
public sealed class CreationLevel1Controller : MonoBehaviour
{
    [SerializeField] private CreationLevel1Socket[] sockets;
    [SerializeField] private TMP_Text statusText;
    [SerializeField] private Button returnToMenuButton;
    [SerializeField] private LevelCompletionPopup completionPopup;
    [SerializeField] private string nextLevelSceneName = "CreationLevel2";

    private readonly HashSet<CreationPieceKind> _completedPieces = new HashSet<CreationPieceKind>();
    private CreationLevel1WorldBuilder _worldBuilder;
    private bool _completed;

    private void Awake()
    {
        if (string.IsNullOrWhiteSpace(nextLevelSceneName))
        {
            nextLevelSceneName = "CreationLevel2";
        }
        _worldBuilder = GetComponentInParent<CreationLevel1WorldBuilder>();

        if (sockets != null)
        {
            foreach (CreationLevel1Socket socket in sockets)
            {
                if (socket != null)
                {
                    socket.Initialize(this);
                }
            }
        }

        if (returnToMenuButton != null)
        {
            returnToMenuButton.onClick.AddListener(ReturnToMenu);
        }
    }

    private void Start()
    {
        bool freshRepeat = LevelCompletionPopup.ConsumePendingFreshRepeat(SceneManager.GetActiveScene().name);
        if (freshRepeat)
        {
            _worldBuilder?.ClearGeneratedElements();
#if UNITY_EDITOR
            GameProgressManager.ClearCurrentEditorPlaySessionFile("godhand_creation_world_a.json");
            GameProgressManager.ClearCurrentEditorPlaySessionFile("godhand_creation_world_b.json");
#endif
        }
        else
        {
            RestoreSavedPlacements();
        }

        if (_completedPieces.Count == 0)
        {
            SetStatus("PLACE THE MOUNTAIN, WATER, AND FOREST SEEDS");
        }
        else if (_completed)
        {
            SetStatus("CREATION COMPLETE  •  LEVEL 2 UNLOCKED");
        }
        else
        {
            SetStatus("CREATION AWAKENS  •  " + _completedPieces.Count + " OF " + sockets.Length + " PLACED");
        }
    }

    private void RestoreSavedPlacements()
    {
        if (_worldBuilder == null || sockets == null || sockets.Length == 0)
            return;

        CreationLevel1Token[] tokens = FindObjectsOfType<CreationLevel1Token>(true);
        foreach (CreationLevel1Socket socket in sockets)
        {
            if (socket == null || !_worldBuilder.HasGeneratedElement(socket.RequiredPiece))
                continue;

            CreationLevel1Token token = Array.Find(tokens,
                candidate => candidate != null && candidate.Kind == socket.RequiredPiece);
            if (socket.RestorePlacedToken(token))
                _completedPieces.Add(socket.RequiredPiece);
        }

        if (_completedPieces.Count >= sockets.Length)
        {
            _completed = true;
            // Recover the progression write if the app closed after the last world
            // element was saved but before the completion callback finished.
            GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 1);
        }
    }

    private void OnDestroy()
    {
        if (returnToMenuButton != null)
        {
            returnToMenuButton.onClick.RemoveListener(ReturnToMenu);
        }
    }

    public void RegisterPlacedPiece(CreationPieceKind piece)
    {
        if (_completed || _completedPieces.Contains(piece))
        {
            return;
        }

        CreationLevel1Socket matchingSocket = sockets == null
            ? null
            : Array.Find(sockets, socket => socket != null && socket.RequiredPiece == piece);
        if (_worldBuilder == null || !_worldBuilder.GeneratePlacedElement(piece, matchingSocket != null ? matchingSocket.transform : null))
        {
            Debug.LogError("A matching Creation Level 1 seed was placed, but its world element could not be generated.", this);
            SetStatus("THE CREATION COULD NOT AWAKEN  •  PLEASE RETURN TO MENU");
            return;
        }

        _completedPieces.Add(piece);

        if (_completedPieces.Count >= sockets.Length)
        {
            _completed = true;
            GameProgressManager.CompleteLevel(GodHandGameMode.Creation, 1);
            SetStatus("CREATION COMPLETE  •  LEVEL 2 UNLOCKED");
            if (completionPopup != null)
            {
                completionPopup.ShowCompleted(GodHandGameMode.Creation, 1, nextLevelSceneName);
            }
        }
        else
        {
            SetStatus("CREATION AWAKENS  •  " + _completedPieces.Count + " OF " + sockets.Length + " PLACED");
        }
    }

    public void ReturnToMenu()
    {
        GodHandMenuFlow.ReturnToModeSelection();
    }

    private void SetStatus(string message)
    {
        if (statusText != null)
        {
            statusText.text = message;
        }
    }
}
