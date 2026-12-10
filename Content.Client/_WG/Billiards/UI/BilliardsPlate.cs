using System.Numerics;
using Content.Client.Stylesheets;
using Content.Shared._WG.Billiards;
using Robust.Client.UserInterface;
using Robust.Client.UserInterface.Controls;

namespace Content.Client._WG.Billiards.UI;

/// <summary>A seated player's name plate: portrait, name, and score, group ball or lives.</summary>
public sealed class BilliardsPlate : PanelContainer
{
    private const float PlateWidth = 184f;
    private const float PipSize = 10f;
    private const float GroupBallSize = 15f;

    private readonly BilliardsPortrait _portrait;
    private readonly Label _name;
    private readonly Label _score;
    private readonly BoxContainer _lives;
    private readonly BilliardsBallRow _group;

    public BilliardsPlate()
    {
        SetWidth = PlateWidth;
        PanelOverride = BilliardsStyles.Plate;

        _portrait = new BilliardsPortrait();
        _name = new Label { ClipText = true, HorizontalExpand = true, VerticalAlignment = VAlignment.Center };
        _score = new Label { StyleClasses = { StyleNano.StyleClassLabelHeadingBigger } };
        _lives = new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 3,
            VerticalAlignment = VAlignment.Center,
        };
        _group = new BilliardsBallRow { SetWidth = GroupBallSize, VerticalAlignment = VAlignment.Center };

        AddChild(new BoxContainer
        {
            Orientation = BoxContainer.LayoutOrientation.Horizontal,
            SeparationOverride = 8,
            Children =
            {
                new PanelContainer
                {
                    PanelOverride = BilliardsStyles.Portrait,
                    VerticalAlignment = VAlignment.Center,
                    Children = { _portrait },
                },
                new BoxContainer
                {
                    Orientation = BoxContainer.LayoutOrientation.Horizontal,
                    HorizontalExpand = true,
                    VerticalAlignment = VAlignment.Center,
                    SeparationOverride = 6,
                    Children = { _name, _group, _score, _lives },
                },
            },
        });
    }

    public void SetPlayer(BilliardsPlayer player, int groupBall, int lifeSlots, bool active, bool compact)
    {
        _portrait.SetEntity(player.Entity, compact);
        _name.Text = player.Name;
        _score.Text = player.Score.ToString();
        _score.Visible = lifeSlots == 0;
        _score.SetOnlyStyleClass(compact ? StyleBase.StyleClassLabelHeading : StyleNano.StyleClassLabelHeadingBigger);
        _group.SetBalls(groupBall > 0 ? 1 << groupBall : 0);
        _group.Visible = groupBall > 0;
        SetLives(player.Score, lifeSlots);
        PanelOverride = active ? BilliardsStyles.PlateActive : BilliardsStyles.Plate;
    }

    private void SetLives(int remaining, int slots)
    {
        while (_lives.ChildCount > slots)
        {
            _lives.RemoveChild(_lives.ChildCount - 1);
        }

        while (_lives.ChildCount < slots)
        {
            _lives.AddChild(new PanelContainer { SetSize = new Vector2(PipSize) });
        }

        for (var index = 0; index < slots; index++)
        {
            ((PanelContainer) _lives.GetChild(index)).PanelOverride =
                index < remaining ? BilliardsStyles.Life : BilliardsStyles.LifeLost;
        }

        _lives.Visible = slots > 0;
    }
}
