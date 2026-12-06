local s,id=GetID()
function s.initial_effect(c)
 local a=Effect.CreateEffect(c);a:SetType(EFFECT_TYPE_ACTIVATE);a:SetCode(EVENT_FREE_CHAIN);a:SetProperty(EFFECT_FLAG_CARD_TARGET);a:SetTarget(s.target);a:SetOperation(s.operation);c:RegisterEffect(a)
 local e=Effect.CreateEffect(c);e:SetType(EFFECT_TYPE_EQUIP);e:SetCode(EFFECT_UPDATE_ATTACK);e:SetValue(500);c:RegisterEffect(e)
 local p=Effect.CreateEffect(c);p:SetType(EFFECT_TYPE_EQUIP);p:SetCode(EFFECT_DESTROY_SUBSTITUTE);p:SetValue(s.sub);c:RegisterEffect(p)
end
function s.sub(e,re,r,rp) return e:GetHandler():IsDestructable() end
function s.target(e,tp,eg,ep,ev,re,r,rp,chk,chkc)
 if chkc then return chkc:IsLocation(LOCATION_MZONE) and chkc:IsFaceup() end
 if chk==0 then return Duel.IsExistingTarget(Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,1,nil) end
 Duel.Hint(HINT_SELECTMSG,tp,HINTMSG_EQUIP);Duel.SelectTarget(tp,Card.IsFaceup,tp,LOCATION_MZONE,LOCATION_MZONE,1,1,nil)
end
function s.operation(e,tp)
 local c=e:GetHandler();local tc=Duel.GetFirstTarget();if not c:IsRelateToEffect(e) or not tc or not tc:IsFaceup() or not tc:IsRelateToEffect(e) then return end
 if Duel.Equip(tp,c,tc) then local x=Effect.CreateEffect(c);x:SetType(EFFECT_TYPE_SINGLE);x:SetCode(EFFECT_EQUIP_LIMIT);x:SetValue(function(e,c)return c==e:GetLabelObject() end);x:SetLabelObject(tc);x:SetReset(RESET_EVENT+RESETS_STANDARD);c:RegisterEffect(x) end
end
