namespace FmManagerRp.Adapter.UI;

/// <summary>
/// The USS classes and element names of FM27's own UI that the plugin's controls carry, so they
/// take FM's look, spacing and scaling instead of bringing their own. Every name is read from
/// the installed game's style sheets and visual tree assets; a name FM drops in an update leaves
/// its control plainer and breaks nothing.
/// </summary>
internal static class FmClasses
{
    // FM's modal dialogs: the layer they are children of, the dimmed backdrop, the card and its button row.
    public const string ModalLayerName = "ModalDialog";
    public const string ModalBackdrop = "sipopup-container";
    public const string ModalCard = "notifications-modal-dialog-default-default";
    public const string ModalActions = "notifications-modal-dialog-actions-default-type-confirm";

    // Text.
    public const string Heading = "heading-md";
    public const string Body = "body-md";
    public const string ButtonLabel = "label-md";
    public const string PrimaryText = "global-text-primary";
    public const string SecondaryText = "global-text-secondary";

    // Buttons; FM puts a button's label in a child text.
    public const string SecondaryButton = "buttons-button-secondary-default";
    public const string PrimaryButton = "buttons-button-primary-default";

    // List rows. FM marks the chosen row of its lists with the table selection background.
    public const string ListRow = "list-popup__item";
    public const string SelectedRow = "virtualised-list__item--selected";

    // FM draws its edit boxes itself: the rule is ".inputs-text-field-default-default-validation-default
    // .bindableeditbox". A bare UI Toolkit text field keeps Unity's light input box, on which FM's
    // light text and white caret cannot be read, so its input (UI Toolkit names it) takes FM's class.
    public const string EditBoxField = "inputs-text-field-default-default-validation-default";
    public const string EditBox = "bindableeditbox";
    public const string TextFieldInputName = "unity-text-input";

    // Layout and spacing.
    public const string Row = "row-direction-normal";
    public const string CentredItems = "align-items-center";
    public const string Stretch = "align-self-stretch-class";
    public const string Centred = "align-self-center-class";
    public const string CardPadding = "padding-global-padding-huge";
    public const string GapAbove = "margin-top-global-gap-regular";
    public const string GapBelow = "margin-bottom-global-gap-regular";
    public const string GapAfter = "margin-right-global-gap-regular";

    /// <summary>The gap FM leaves below each block of the manager-creation Name step.</summary>
    public const string StepBlockGap = "margin-bottom-16";
}
